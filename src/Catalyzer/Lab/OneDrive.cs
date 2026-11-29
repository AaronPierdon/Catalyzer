using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;
using Microsoft.Win32;

namespace Catalyzer.Lab
{
    /// <summary>
    /// OneDrive through Microsoft Graph, signed in with MSAL (Microsoft's own sign-in library).
    /// - Sign-in opens the system browser once (redirect http://localhost, the standard for .NET desktop apps); after
    ///   that tokens refresh silently. The token cache is encrypted for this Windows account (DPAPI) in
    ///   %LOCALAPPDATA%\Catalyzer\msal.cache. Catalyzer never logs or shows a token.
    /// - Permissions: Files.ReadWrite (your own files) and User.Read (your name). Delegated only: the app can do what
    ///   you can, in your own OneDrive, while you're signed in.
    /// - Paths are OneDrive-relative with forward slashes ("[+] Me/The New Lab"), so settings work on any PC; the local
    ///   copy is found through the OneDrive client's own registry entry.
    /// </summary>
    public static class OneDrive
    {
        /// <summary>The Azure app registration "The Lab" (a public client: an id, not a secret). Settings can override it.</summary>
        public const string DefaultClientId = "5f53e7f7-5d7c-4cbd-b48c-e3ade28af822";
        private static readonly string[] Scopes = { "Files.ReadWrite", "User.Read" };
        private const string GraphBase = "https://graph.microsoft.com/v1.0/";

        public static string ClientId = DefaultClientId;
        public static string CacheFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Catalyzer");

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static IPublicClientApplication _app;

        static OneDrive() { Http.DefaultRequestHeaders.UserAgent.ParseAdd("Catalyzer-TheLab/1.0"); }

        private static async Task<IPublicClientApplication> App()
        {
            if (_app != null) return _app;
            await Gate.WaitAsync();
            try
            {
                if (_app != null) return _app;
                var app = PublicClientApplicationBuilder.Create(ClientId)
                    .WithAuthority(AadAuthorityAudience.AzureAdAndPersonalMicrosoftAccount)
                    .WithRedirectUri("http://localhost")
                    .WithClientName("The Lab (Catalyzer)")
                    .Build();
                Directory.CreateDirectory(CacheFolder);
                var props = new StorageCreationPropertiesBuilder("msal.cache", CacheFolder).Build();   // Windows: DPAPI, this user only
                var helper = await MsalCacheHelper.CreateAsync(props);
                helper.RegisterCache(app.UserTokenCache);
                _app = app;
                return app;
            }
            finally { Gate.Release(); }
        }

        /// <summary>Who's signed in (the account's username), or null. Never opens anything.</summary>
        public static async Task<string> SignedInAs()
        {
            try
            {
                var app = await App();
                var acc = (await app.GetAccountsAsync()).FirstOrDefault();
                if (acc == null) return null;
                await app.AcquireTokenSilent(Scopes, acc).ExecuteAsync();   // proves the refresh token still works
                return acc.Username;
            }
            catch (MsalUiRequiredException) { return null; }
            catch (Exception ex) { Log.Write("onedrive: " + ex.Message); return null; }
        }

        /// <summary>Sign in in the system browser (pick an account, consent once). Returns the username.</summary>
        public static async Task<string> SignIn(CancellationToken ct)
        {
            var app = await App();
            var r = await app.AcquireTokenInteractive(Scopes)
                .WithUseEmbeddedWebView(false)
                .WithPrompt(Prompt.SelectAccount)
                .WithSystemWebViewOptions(new SystemWebViewOptions
                {
                    HtmlMessageSuccess = Page("Signed in", "The Lab can reach your OneDrive now. You can close this tab."),
                    HtmlMessageError = Page("Sign-in didn't finish", "Close this tab and try again from The Lab. ({0}: {1})"),
                })
                .ExecuteAsync(ct);
            return r.Account.Username;
        }

        private static string Page(string title, string text) =>
            "<html><head><title>The Lab</title></head><body style='background:#05080c;color:#cfe;font-family:Segoe UI,sans-serif;display:flex;" +
            "align-items:center;justify-content:center;height:100vh;margin:0'><div style='text-align:center'><div style='font-size:28px;letter-spacing:4px;color:#24F0C6'>" +
            WebUtility.HtmlEncode(title).ToUpperInvariant() + "</div><div style='margin-top:12px;opacity:.75'>" + text + "</div></div></body></html>";

        /// <summary>Forget every account and token on this PC (the consent stays in your Microsoft account).</summary>
        public static async Task SignOut()
        {
            var app = await App();
            foreach (var a in await app.GetAccountsAsync()) await app.RemoveAsync(a);
        }

        private static async Task<string> Token()
        {
            var app = await App();
            var acc = (await app.GetAccountsAsync()).FirstOrDefault() ?? throw new NotSignedInException();
            try { return (await app.AcquireTokenSilent(Scopes, acc).ExecuteAsync()).AccessToken; }
            catch (MsalUiRequiredException) { throw new NotSignedInException(); }
        }

        public sealed class NotSignedInException : Exception { public NotSignedInException() : base("not signed in to OneDrive") { } }

        public sealed class GraphException : Exception
        {
            public int Status; public string Code;
            public GraphException(int status, string code, string message) : base("OneDrive " + status + (code != null ? " " + code : "") + ": " + message) { Status = status; Code = code; }
        }

        // ------------------------------------------------------------------ Graph

        public sealed class Item
        {
            public string Id, Name, WebUrl, DriveId, DriveType;
            public bool IsFolder;
            public static Item From(JsonElement e)
            {
                string S(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var pr = e.TryGetProperty("parentReference", out var p) ? p : default;
                return new Item
                {
                    Id = S(e, "id"), Name = S(e, "name"), WebUrl = S(e, "webUrl"), IsFolder = e.TryGetProperty("folder", out _),
                    DriveId = S(pr, "driveId"), DriveType = S(pr, "driveType"),
                };
            }
        }

        /// <summary>One Graph call with the token, JSON in and out. Retries throttling (429) and brief outages
        /// (502/503/504) up to 3 times, honouring Retry-After. Errors come back as <see cref="GraphException"/>.</summary>
        private static async Task<JsonDocument> Send(HttpMethod method, string path, object body = null, CancellationToken ct = default)
        {
            for (int attempt = 0; ; attempt++)
            {
                var token = await Token();
                using var req = new HttpRequestMessage(method, GraphBase + path);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (body != null) req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                HttpResponseMessage res;
                try { res = await Http.SendAsync(req, ct); }
                catch (HttpRequestException) when (attempt < 2) { await Task.Delay(1500 * (attempt + 1), ct); continue; }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt < 2) { continue; }   // a timeout, not a cancel
                using (res)
                {
                    var code = (int)res.StatusCode;
                    if ((code == 429 || code == 502 || code == 503 || code == 504) && attempt < 3)
                    {
                        var wait = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 << attempt);
                        await Task.Delay(wait > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : wait, ct);
                        continue;
                    }
                    var text = await res.Content.ReadAsStringAsync(ct);
                    if (!res.IsSuccessStatusCode)
                    {
                        string c = null, m = res.ReasonPhrase;
                        try
                        {
                            using var d = JsonDocument.Parse(text);
                            if (d.RootElement.TryGetProperty("error", out var er))
                            {
                                if (er.TryGetProperty("code", out var cc)) c = cc.GetString();
                                if (er.TryGetProperty("message", out var mm)) m = mm.GetString();
                            }
                        }
                        catch { }
                        throw new GraphException(code, c, m);
                    }
                    return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
                }
            }
        }

        /// <summary>"[+] Me/The New Lab" → "%5B%2B%5D%20Me/The%20New%20Lab" (each segment escaped, '/' kept).</summary>
        public static string EncodePath(string rel) => string.Join("/", Segments(rel).Select(Uri.EscapeDataString));

        public static IEnumerable<string> Segments(string rel) => (rel ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".");

        /// <summary>The drive itself: "personal" or "business" (decides where the local copy lives).</summary>
        public static async Task<string> DriveType(CancellationToken ct = default)
        {
            using var d = await Send(HttpMethod.Get, "me/drive?$select=id,driveType", null, ct);
            return d.RootElement.TryGetProperty("driveType", out var t) ? t.GetString() : null;
        }

        /// <summary>The item at an OneDrive-relative path ("" = the root), or null if there's nothing there.</summary>
        public static async Task<Item> ItemByPath(string rel, CancellationToken ct = default)
        {
            var enc = EncodePath(rel);
            try
            {
                using var d = await Send(HttpMethod.Get, enc == "" ? "me/drive/root" : "me/drive/root:/" + enc, null, ct);
                return Item.From(d.RootElement);
            }
            catch (GraphException ex) when (ex.Status == 404) { return null; }
        }

        /// <summary>A new folder under <paramref name="parentId"/>. If one by that name is there already: with
        /// <paramref name="reuse"/> it's returned as it is (existed = true), else a GraphException 409 nameAlreadyExists.</summary>
        public static async Task<(Item item, bool existed)> CreateFolder(string parentId, string name, bool reuse, CancellationToken ct = default)
        {
            try
            {
                using var d = await Send(HttpMethod.Post, "me/drive/items/" + Uri.EscapeDataString(parentId) + "/children",
                    new Dictionary<string, object> { ["name"] = name, ["folder"] = new { }, ["@microsoft.graph.conflictBehavior"] = "fail" }, ct);
                return (Item.From(d.RootElement), false);
            }
            catch (GraphException ex) when (ex.Status == 409 && reuse)
            {
                using var d = await Send(HttpMethod.Get, "me/drive/items/" + Uri.EscapeDataString(parentId) + ":/" + Uri.EscapeDataString(name), null, ct);
                var it = Item.From(d.RootElement);
                if (!it.IsFolder) throw new GraphException(409, "nameAlreadyExists", "'" + name + "' is a file, not a folder");
                return (it, true);
            }
        }

        /// <summary>A small text file (under 4 MB) into a folder; never replaces one that's there (false then).</summary>
        public static async Task<bool> UploadTextIfMissing(string folderId, string name, string text, CancellationToken ct = default)
        {
            for (int attempt = 0; ; attempt++)
            {
                var token = await Token();
                using var req = new HttpRequestMessage(HttpMethod.Put, GraphBase + "me/drive/items/" + Uri.EscapeDataString(folderId) + ":/" + Uri.EscapeDataString(name) + ":/content?@microsoft.graph.conflictBehavior=fail");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                req.Content = new StringContent(text, Encoding.UTF8, "text/plain");
                using var res = await Http.SendAsync(req, ct);
                var code = (int)res.StatusCode;
                if (code == 409) return false;
                if ((code == 429 || code >= 502) && attempt < 3) { await Task.Delay(res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 << attempt), ct); continue; }
                if (!res.IsSuccessStatusCode) throw new GraphException(code, null, res.ReasonPhrase);
                return true;
            }
        }

        /// <summary>Send the item at an OneDrive-relative path to OneDrive's recycle bin. False if nothing was there.</summary>
        public static async Task<bool> DeleteByPath(string rel, CancellationToken ct = default)
        {
            var it = await ItemByPath(rel, ct);
            if (it == null) return false;
            if (string.IsNullOrEmpty(rel) || Segments(rel).Count() < 2) throw new InvalidOperationException("refusing to delete a top-level OneDrive folder: " + rel);
            using var _ = await Send(HttpMethod.Delete, "me/drive/items/" + Uri.EscapeDataString(it.Id), null, ct);
            return true;
        }

        /// <summary>The folders directly inside a folder (names only matter here; up to 1000).</summary>
        public static async Task<List<Item>> Children(string id, CancellationToken ct = default)
        {
            var list = new List<Item>();
            string next = "me/drive/items/" + Uri.EscapeDataString(id) + "/children?$select=id,name,webUrl,folder,parentReference&$top=200";
            for (int page = 0; next != null && page < 5; page++)
            {
                using var d = await Send(HttpMethod.Get, next, null, ct);
                foreach (var e in d.RootElement.GetProperty("value").EnumerateArray()) list.Add(Item.From(e));
                next = d.RootElement.TryGetProperty("@odata.nextLink", out var nl) ? nl.GetString()?.Replace(GraphBase, "") : null;
            }
            return list;
        }

        // ------------------------------------------------------------------ the local copy (the OneDrive client)

        /// <summary>Where the OneDrive client keeps this drive on this PC (null if it isn't set up here).
        /// <paramref name="driveType"/>: "personal" (default) or "business".</summary>
        public static string LocalRoot(string driveType = "personal")
        {
            try
            {
                using var accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
                if (accounts != null)
                {
                    var names = accounts.GetSubKeyNames();
                    var want = string.Equals(driveType, "business", StringComparison.OrdinalIgnoreCase)
                        ? names.Where(n => n.StartsWith("Business", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n)
                        : names.Where(n => n.Equals("Personal", StringComparison.OrdinalIgnoreCase));
                    foreach (var n in want)
                    {
                        using var k = accounts.OpenSubKey(n);
                        if (k?.GetValue("UserFolder") is string f && Directory.Exists(f)) return f.TrimEnd('\\');
                    }
                }
            }
            catch (Exception ex) { Log.Write("onedrive registry: " + ex.Message); }
            var env = string.Equals(driveType, "business", StringComparison.OrdinalIgnoreCase) ? Environment.GetEnvironmentVariable("OneDriveCommercial") : Environment.GetEnvironmentVariable("OneDriveConsumer") ?? Environment.GetEnvironmentVariable("OneDrive");
            return !string.IsNullOrEmpty(env) && Directory.Exists(env) ? env.TrimEnd('\\') : null;
        }

        /// <summary>C:\Users\me\OneDrive\[+] Me\The New Lab → "[+] Me/The New Lab" (null when it's outside the OneDrive root).</summary>
        public static string ToRel(string local, string root)
        {
            if (string.IsNullOrEmpty(local) || string.IsNullOrEmpty(root)) return null;
            var full = Path.GetFullPath(local).TrimEnd('\\');
            var r = Path.GetFullPath(root).TrimEnd('\\');
            if (string.Equals(full, r, StringComparison.OrdinalIgnoreCase)) return "";
            if (!full.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) return null;
            return full.Substring(r.Length + 1).Replace('\\', '/');
        }

        /// <summary>"[+] Me/The New Lab" + "MOSS" → C:\Users\me\OneDrive\[+] Me\The New Lab\MOSS (null without a root).</summary>
        public static string ToLocal(string root, params string[] rel)
        {
            if (string.IsNullOrEmpty(root)) return null;
            var parts = new List<string> { root };
            foreach (var r in rel) parts.AddRange(Segments(r));
            return Path.Combine(parts.ToArray());
        }

        /// <summary>A path joined for Graph: "a/b" + "c" → "a/b/c".</summary>
        public static string Join(params string[] rel) => string.Join("/", rel.SelectMany(Segments));
    }
}
