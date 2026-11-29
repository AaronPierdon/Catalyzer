using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Catalyzer.Lab
{
    /// <summary>
    /// The Lab's keys in a project's catalyzer.json (docs/design/MANIFEST.md → The Lab): id, type, parent, lab, code.
    /// Edits keep every other key and its order; the file is written atomically (temp file + replace), so a crash never
    /// leaves half a manifest. Comments in a hand-written file don't survive an edit (System.Text.Json drops them):
    /// <see cref="HasComments"/> lets the UI say so first.
    /// </summary>
    public static class LabManifest
    {
        public const string FileName = "catalyzer.json";
        public const string KeyId = "id", KeyType = "type", KeyParent = "parent", KeyLab = "lab", KeyCode = "code", KeyGroup = "group";

        private static readonly JsonDocumentOptions ReadOpt = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        private static readonly JsonSerializerOptions WriteOpt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static string PathIn(string folder) => Path.Combine(folder, FileName);

        /// <summary>The manifest as an object (an empty one when there's no file). Throws on a file that isn't JSON:
        /// never overwrite something we can't read.</summary>
        public static JsonObject Load(string folder)
        {
            var f = PathIn(folder);
            if (!File.Exists(f)) return new JsonObject();
            var text = File.ReadAllText(f);
            if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
            var node = JsonNode.Parse(text, documentOptions: ReadOpt);
            return node as JsonObject ?? throw new InvalidDataException(FileName + " isn't a JSON object");
        }

        /// <summary>Does the file have // or /* */ comments (outside strings)? An edit would drop them.</summary>
        public static bool HasComments(string folder)
        {
            var f = PathIn(folder);
            if (!File.Exists(f)) return false;
            var s = File.ReadAllText(f);
            bool inStr = false;
            for (int i = 0; i < s.Length - 1; i++)
            {
                char c = s[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (c == '"') inStr = true;
                else if (c == '/' && (s[i + 1] == '/' || s[i + 1] == '*')) return true;
            }
            return false;
        }

        /// <summary>Set (or with null, remove) keys, keep the rest, write atomically. Returns the new text.</summary>
        public static string Set(string folder, IDictionary<string, JsonNode> changes)
        {
            var o = Load(folder);
            foreach (var kv in changes)
            {
                if (kv.Value == null) o.Remove(kv.Key);
                else o[kv.Key] = kv.Value.DeepClone();
            }
            var text = Order(o).ToJsonString(WriteOpt) + "\n";
            WriteAtomic(PathIn(folder), text);
            return text;
        }

        /// <summary>name and description first, then the Lab keys, then everything else as it was.</summary>
        private static JsonObject Order(JsonObject o)
        {
            var first = new[] { "name", "description", KeyId, KeyType, KeyGroup, KeyParent, KeyLab, KeyCode };
            var n = new JsonObject();
            foreach (var k in first) if (o.TryGetPropertyValue(k, out var v)) n[k] = v?.DeepClone();
            foreach (var kv in o) if (!first.Contains(kv.Key)) n[kv.Key] = kv.Value?.DeepClone();
            return n;
        }

        public static void WriteAtomic(string path, string text)
        {
            var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null, true);
                else File.Move(tmp, path);
            }
            catch { try { File.Delete(tmp); } catch { } throw; }
        }

        // ------------------------------------------------------------------ reading the Lab keys from the scanned manifest

        /// <summary>A project's Lab facts, read from the raw key → value map Projects.Read keeps (Project.Extra).</summary>
        public sealed class Facts
        {
            public string Id, Type, Parent, Lab, Group;
            public bool? Code;
        }

        public static Facts Read(IReadOnlyDictionary<string, string> extra)
        {
            string X(string k) => extra != null && extra.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            var f = new Facts
            {
                Id = LabTypes.IsId(X(KeyId)) ? X(KeyId) : null,
                Type = LabTypes.Find(X(KeyType))?.Id,
                Parent = LabTypes.IsId(X(KeyParent)) ? X(KeyParent) : null,
                Lab = LabTypes.LabPath(X(KeyLab)),
                Group = X(KeyGroup) is string g && System.Text.RegularExpressions.Regex.IsMatch(g, "^[a-z]{2,20}$") ? g : null,
            };
            if (X(KeyCode) is string c && bool.TryParse(c, out var b)) f.Code = b;
            return f;
        }

        /// <summary>The "lab" value is a single folder name under the Lab root: no paths, nothing that climbs out.</summary>
        public static string LabFolderName(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            v = v.Trim();
            if (v == "." || v == ".." || v.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return null;
            if (v.EndsWith(".") || v.EndsWith(" ")) return null;
            return v;
        }
    }
}
