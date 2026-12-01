using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Google Tasks as the File Cabinet's way in (Aaron, 2026-11-30): the phone widget stays the quick capture; Catalyzer
    /// reads a list, saves each item as an idea or a note, reads the file back, and only then marks the task done in
    /// Google Tasks (still recoverable there). Tasks is never storage.
    ///
    /// Sign-in is OAuth 2.0 for installed apps: the system browser, a loopback redirect (127.0.0.1, a free port) and
    /// PKCE. It needs Aaron's own Google Cloud "Desktop app" client (id + secret; for an installed app the secret isn't
    /// confidential). Scope: tasks. The refresh token is kept encrypted for this Windows account (DPAPI) in
    /// %LOCALAPPDATA%\Catalyzer\google.token; nothing is logged or shown.
    /// </summary>
    public static class GoogleTasks
    {
        public const string Scope = "https://www.googleapis.com/auth/tasks";
        public static string ClientId, ClientSecret;
        public static string TokenFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer", "google.token");
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        private static string _access; private static DateTime _accessUntil;

        public sealed class TaskList { public string Id = "", Title = ""; }
        public sealed class GTask { public string Id = "", Title = "", Notes = ""; public DateTime? Updated; }

        public static bool Configured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
        public static bool SignedIn => File.Exists(TokenFile);

        // ------------------------------------------------------------------ sign-in

        public static async Task SignIn(CancellationToken ct)
        {
            if (!Configured) throw new InvalidOperationException("set the Google client id and secret first (Settings → Google Tasks)");
            var verifier = B64(RandomNumberGenerator.GetBytes(32));
            var challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var state = B64(RandomNumberGenerator.GetBytes(16));
            int port; { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); }
            var redirect = "http://127.0.0.1:" + port + "/";
            using var listener = new HttpListener();
            listener.Prefixes.Add(redirect);
            listener.Start();
            var url = "https://accounts.google.com/o/oauth2/v2/auth?client_id=" + Uri.EscapeDataString(ClientId) + "&redirect_uri=" + Uri.EscapeDataString(redirect) +
                      "&response_type=code&scope=" + Uri.EscapeDataString(Scope) + "&code_challenge=" + challenge + "&code_challenge_method=S256&state=" + state +
                      "&access_type=offline&prompt=consent";
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            var ctxTask = listener.GetContextAsync();
            var done = await Task.WhenAny(ctxTask, Task.Delay(TimeSpan.FromMinutes(5), ct));
            if (done != ctxTask) throw new TimeoutException("no answer from the browser in 5 minutes");
            var ctx = ctxTask.Result;
            var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url.Query);
            var page = Encoding.UTF8.GetBytes("<html><body style='font-family:Segoe UI;background:#061210;color:#7CF5C8;padding:40px'><h2>Catalyzer is signed in to Google Tasks.</h2>You can close this tab.</body></html>");
            ctx.Response.ContentType = "text/html; charset=utf-8"; ctx.Response.ContentLength64 = page.Length;
            await ctx.Response.OutputStream.WriteAsync(page, ct); ctx.Response.Close();
            if (q["state"] != state) throw new InvalidOperationException("the browser's answer didn't match (state)");
            if (q["error"] is string err) throw new InvalidOperationException("Google said: " + err);
            var code = q["code"] ?? throw new InvalidOperationException("no code from Google");
            var tok = await Token(new Dictionary<string, string> { ["code"] = code, ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier }, ct);
            if (tok.refresh == null) throw new InvalidOperationException("Google gave no refresh token (remove Catalyzer's access in your Google account, then sign in again)");
            SaveRefresh(tok.refresh);
        }

        public static void SignOut() { try { File.Delete(TokenFile); } catch { } _access = null; }

        private static async Task<(string access, string refresh, int expires)> Token(Dictionary<string, string> form, CancellationToken ct)
        {
            using var r = await Http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(form), ct);
            var body = await r.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException("Google token: " + (root.TryGetProperty("error_description", out var d) ? d.GetString() : root.TryGetProperty("error", out var e) ? e.GetString() : r.StatusCode.ToString()));
            string S(string k) => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int expires = root.TryGetProperty("expires_in", out var x) && x.TryGetInt32(out var xi) ? xi : 3600;
            _access = S("access_token"); _accessUntil = DateTime.UtcNow.AddSeconds(expires - 60);
            return (_access, S("refresh_token"), expires);
        }

        private static void SaveRefresh(string refresh)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TokenFile));
            File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(refresh), null, DataProtectionScope.CurrentUser));
        }

        private static async Task<string> Access(CancellationToken ct)
        {
            if (_access != null && DateTime.UtcNow < _accessUntil) return _access;
            if (!SignedIn) throw new InvalidOperationException("not signed in to Google Tasks (Settings → Google Tasks)");
            if (!Configured) throw new InvalidOperationException("set the Google client id and secret first (Settings → Google Tasks)");
            var refresh = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), null, DataProtectionScope.CurrentUser));
            try
            {
                var t = await Token(new Dictionary<string, string> { ["refresh_token"] = refresh, ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["grant_type"] = "refresh_token" }, ct);
                return t.access;
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("expired") || ex.Message.Contains("revoked") || ex.Message.Contains("invalid_grant"))
            {
                // a dead sign-in: forget it so Settings offers SIGN IN again. In "Testing" Google ends it after 7 days.
                SignOut();
                throw new InvalidOperationException("the Google sign-in has expired or was removed. If your Google Cloud app's audience is still \"Testing\", press Publish app there (sign-ins then last), then SIGN IN WITH GOOGLE again in Settings → Google Tasks.");
            }
        }

        private static async Task<string> Call(HttpMethod m, string url, string json, CancellationToken ct)
        {
            for (int attempt = 0; ; attempt++)
            {
                using var req = new HttpRequestMessage(m, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Access(ct));
                if (json != null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                using var r = await Http.SendAsync(req, ct);
                var body = await r.Content.ReadAsStringAsync(ct);
                if (r.IsSuccessStatusCode) return body;
                if (r.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { _access = null; continue; }
                if (((int)r.StatusCode == 429 || (int)r.StatusCode >= 500) && attempt < 3) { await Task.Delay(1500 * (attempt + 1), ct); continue; }
                throw new InvalidOperationException("Google Tasks: " + (int)r.StatusCode + " " + r.ReasonPhrase);
            }
        }

        // ------------------------------------------------------------------ the API

        public static async Task<List<TaskList>> Lists(CancellationToken ct = default) =>
            ParseLists(await Call(HttpMethod.Get, "https://tasks.googleapis.com/tasks/v1/users/@me/lists?maxResults=100", null, ct));

        /// <summary>The open tasks in a list (all pages).</summary>
        public static async Task<List<GTask>> Tasks(string listId, CancellationToken ct = default)
        {
            var all = new List<GTask>(); string page = null;
            do
            {
                var body = await Call(HttpMethod.Get, "https://tasks.googleapis.com/tasks/v1/lists/" + Uri.EscapeDataString(listId) + "/tasks?showCompleted=false&showHidden=false&maxResults=100" + (page != null ? "&pageToken=" + Uri.EscapeDataString(page) : ""), null, ct);
                all.AddRange(ParseTasks(body, out page));
            } while (page != null);
            return all;
        }

        public static Task Complete(string listId, string taskId, CancellationToken ct = default) =>
            Call(HttpMethod.Patch, "https://tasks.googleapis.com/tasks/v1/lists/" + Uri.EscapeDataString(listId) + "/tasks/" + Uri.EscapeDataString(taskId), "{\"status\":\"completed\"}", ct);

        public enum Link { Ok, Renamed, Gone }

        /// <summary>A chosen list is locked in by its id (Google's ids never change); its title is only what Aaron saw.
        /// Renamed in Tasks: still linked, say so. Gone (deleted, or another account): the link is broken.</summary>
        public static (Link state, string nowTitle) Check(string id, string title, IEnumerable<TaskList> lists)
        {
            var l = lists?.FirstOrDefault(x => x.Id == id);
            if (l == null) return (Link.Gone, null);
            return (l.Title == (title ?? "") ? Link.Ok : Link.Renamed, l.Title);
        }

        public static List<TaskList> ParseLists(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<TaskList>();
            if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var i in items.EnumerateArray())
                    list.Add(new TaskList { Id = i.GetProperty("id").GetString() ?? "", Title = i.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "" });
            return list;
        }

        public static List<GTask> ParseTasks(string json, out string nextPage)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            nextPage = root.TryGetProperty("nextPageToken", out var np) ? np.GetString() : null;
            var list = new List<GTask>();
            if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var i in items.EnumerateArray())
                {
                    string S(string k) => i.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    if (S("status") == "completed" || i.TryGetProperty("deleted", out var del) && del.ValueKind == JsonValueKind.True) continue;
                    list.Add(new GTask { Id = S("id") ?? "", Title = (S("title") ?? "").Trim(), Notes = (S("notes") ?? "").Trim(), Updated = DateTimeOffset.TryParse(S("updated"), out var u) ? u.LocalDateTime : null });
                }
            return list;
        }

        // ------------------------------------------------------------------ import (the safe part, tested with fakes)

        public sealed class ImportResult { public int Saved, AlreadyHere, Skipped, Failed; public List<string> Problems = new List<string>(); public string Say => Saved + " SAVED" + (AlreadyHere > 0 ? "  //  " + AlreadyHere + " ALREADY HERE" : "") + (Skipped > 0 ? "  //  " + Skipped + " EMPTY, LEFT" : "") + (Failed > 0 ? "  //  " + Failed + " FAILED (STILL IN TASKS)" : ""); }

        /// <summary>Each task → a file in <paramref name="folder"/> (an idea or a note), read back, THEN marked done. A task
        /// whose id is already in a file there is only marked done (a re-run after a crash never duplicates). A task that
        /// fails stays open in Google Tasks.</summary>
        /// <param name="namer">2.4.0: makes the short title from the task's whole text (the local AI, or the fallback).
        /// Aaron types the idea into the widget's one box, so Google's title is the text, not a title.</param>
        public static async Task<ImportResult> Import(IEnumerable<GTask> tasks, string folder, bool asIdeas, Func<GTask, Task> complete, Func<string, Task<Titles.Named>> namer = null)
        {
            var r = new ImportResult();
            var known = new HashSet<string>(CabinetFiles.List(folder).Where(e => e.Task != null).Select(e => e.Task), StringComparer.Ordinal);
            foreach (var t in tasks)
            {
                if (t.Title == "" && t.Notes == "") { r.Skipped++; continue; }
                try
                {
                    if (known.Contains(t.Id)) r.AlreadyHere++;
                    else
                    {
                        var text = (t.Title + (t.Notes != "" ? "\n\n" + t.Notes : "")).Trim();
                        var named = namer != null ? await namer(text) : Titles.Fallback(text);
                        var path = asIdeas
                            ? CabinetFiles.NewIdea(folder, named.Title, text, "google-tasks", t.Updated, t.Id, named)
                            : CabinetFiles.NewNote(folder, text, "google-tasks", t.Updated, t.Id, named);
                        var back = CabinetFiles.Read(path);
                        if (back.Task != t.Id) throw new IOException("the saved file didn't read back");
                        known.Add(t.Id);
                        r.Saved++;
                    }
                    await complete(t);
                }
                catch (Exception ex) { r.Failed++; r.Problems.Add((t.Title == "" ? "(no title)" : t.Title) + ": " + ex.Message); }
            }
            return r;
        }

        private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
