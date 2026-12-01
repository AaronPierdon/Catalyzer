using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// The local AI (2.4.0): Ollama on this PC (127.0.0.1 only), reached as a standard <see cref="IChatClient"/> so the
    /// rest of Catalyzer never knows which engine it is. Swapping to a model built into Catalyzer, a cloud model or
    /// Claude later means another IChatClient, not a rewrite. SET UP AI installs Ollama (winget), starts it and
    /// downloads the model with progress. Nothing leaves the PC.
    /// </summary>
    public static class LocalAi
    {
        public const string DefaultEndpoint = "http://127.0.0.1:11434", DefaultModel = "qwen3.5:4b";
        public static string Endpoint = DefaultEndpoint, Model = DefaultModel;
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(60) };

        public static IChatClient Client() => new OllamaChat(Endpoint, Model);

        public static string Exe()
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
            if (File.Exists(p)) return p;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { var q = Path.Combine(dir.Trim(), "ollama.exe"); if (File.Exists(q)) return q; } catch { }
            return null;
        }

        public sealed class Status { public bool Installed, Running, HasModel; public string Version; public List<string> Models = new List<string>(); public string Say; }

        public static async Task<Status> Check(CancellationToken ct = default)
        {
            var s = new Status { Installed = Exe() != null };
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(3000);
                using var v = JsonDocument.Parse(await Http.GetStringAsync(Endpoint + "/api/version", cts.Token));
                s.Running = true; s.Version = v.RootElement.TryGetProperty("version", out var vv) ? vv.GetString() : "";
                using var t = JsonDocument.Parse(await Http.GetStringAsync(Endpoint + "/api/tags", cts.Token));
                foreach (var m in t.RootElement.GetProperty("models").EnumerateArray()) s.Models.Add(m.GetProperty("name").GetString());
                s.HasModel = s.Models.Any(m => m == Model || m == Model + ":latest");
            }
            catch { }
            s.Say = !s.Installed && !s.Running ? "NOT SET UP" : !s.Running ? "INSTALLED, NOT RUNNING" : !s.HasModel ? "RUNNING, NO " + Model.ToUpperInvariant() : "READY  //  " + Model.ToUpperInvariant() + "  //  OLLAMA " + s.Version;
            return s;
        }

        /// <summary>True when titles can come from the model right now.</summary>
        public static async Task<bool> Ready() => (await Check()).HasModel;

        /// <summary>SET UP AI: install Ollama if missing, start it, download the model. Reports progress in plain words.</summary>
        public static async Task SetUp(Action<string> say, CancellationToken ct = default)
        {
            if (Exe() == null)
            {
                say("INSTALLING OLLAMA (WINGET)...");
                var psi = new ProcessStartInfo("winget", "install --id Ollama.Ollama -e --silent --accept-source-agreements --accept-package-agreements --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using var p = Process.Start(psi);
                await p.WaitForExitAsync(ct);
                if (Exe() == null) throw new InvalidOperationException("Ollama didn't install (winget exit " + p.ExitCode + "). Install it from ollama.com, then SET UP AI again.");
            }
            if (!(await Check(ct)).Running)
            {
                say("STARTING OLLAMA...");
                Process.Start(new ProcessStartInfo(Exe(), "serve") { UseShellExecute = false, CreateNoWindow = true });
                for (int i = 0; i < 20 && !(await Check(ct)).Running; i++) await Task.Delay(500, ct);
                if (!(await Check(ct)).Running) throw new InvalidOperationException("Ollama didn't start.");
            }
            if (!(await Check(ct)).HasModel)
            {
                say("DOWNLOADING " + Model.ToUpperInvariant() + "...");
                using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint + "/api/pull") { Content = new StringContent(JsonSerializer.Serialize(new { model = Model, stream = true }), Encoding.UTF8, "application/json") };
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                using var rd = new StreamReader(await resp.Content.ReadAsStreamAsync(ct));
                string line; int last = -1;
                while ((line = await rd.ReadLineAsync(ct)) != null)
                {
                    using var j = JsonDocument.Parse(line);
                    var r = j.RootElement;
                    if (r.TryGetProperty("error", out var err)) throw new InvalidOperationException(err.GetString());
                    if (r.TryGetProperty("total", out var tot) && r.TryGetProperty("completed", out var done) && tot.GetInt64() > 0)
                    {
                        var pct = (int)(done.GetInt64() * 100 / tot.GetInt64());
                        if (pct != last && pct % 5 == 0) { last = pct; say("DOWNLOADING " + Model.ToUpperInvariant() + "  " + pct + " %"); }
                    }
                }
            }
            say("LOCAL AI READY  //  " + Model.ToUpperInvariant());
        }

        /// <summary>Ollama's chat API as an IChatClient. Thinking is switched off (titles need none).</summary>
        private sealed class OllamaChat : IChatClient
        {
            private readonly string _endpoint, _model;
            public OllamaChat(string endpoint, string model) { _endpoint = endpoint.TrimEnd('/'); _model = model; }

            public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, CancellationToken cancellationToken = default)
            {
                var body = new Dictionary<string, object>
                {
                    ["model"] = options?.ModelId ?? _model,
                    ["messages"] = messages.Select(m => new { role = m.Role.Value, content = m.Text }).ToArray(),
                    ["stream"] = false, ["think"] = false, ["keep_alive"] = "10m",
                    ["options"] = new Dictionary<string, object> { ["temperature"] = options?.Temperature ?? 0.2f, ["num_predict"] = options?.MaxOutputTokens ?? 64 },
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, _endpoint + "/api/chat") { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
                using var resp = await Http.SendAsync(req, cancellationToken);
                var text = await resp.Content.ReadAsStringAsync(cancellationToken);
                if (!resp.IsSuccessStatusCode) throw new InvalidOperationException("Ollama: " + (int)resp.StatusCode + " " + text);
                using var j = JsonDocument.Parse(text);
                var content = j.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, content)) { ModelId = options?.ModelId ?? _model };
            }

            public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                var r = await GetResponseAsync(messages, options, cancellationToken);
                yield return new ChatResponseUpdate(ChatRole.Assistant, r.Text);
            }

            public object GetService(Type serviceType, object serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;
            public void Dispose() { }
        }
    }
}
