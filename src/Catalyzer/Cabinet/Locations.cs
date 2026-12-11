using System;
using System.Collections.Generic;
using System.IO;
using Catalyzer.Lab;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Where Catalyzer's three homes are (spec revision 2026-11-30 20:49): the File Cabinet's Ideas, Notes and Lists,
    /// The Lab, and The Warehouse. Each is a setting. A folder inside OneDrive is stored relative to the OneDrive root
    /// ("od:[+] Me/The File Cabinet/Ideas") so the setting works on every PC; anything else is stored as it is. Unset,
    /// a place defaults to its usual spot next to The Lab (The File Cabinet\Ideas, The Warehouse...).
    /// </summary>
    public static class Locations
    {
        public enum Place { Ideas, Notes, Lists, Warehouse, Files }

        public static string Key(Place p) => p.ToString().ToLowerInvariant();

        /// <summary>The local folder for a place (it may not exist yet), or null when neither set nor derivable.</summary>
        public static string Get(Place p, string labLocal, IReadOnlyDictionary<string, string> places, string oneDriveRoot)
        {
            if (places != null && places.TryGetValue(Key(p), out var v) && !string.IsNullOrWhiteSpace(v))
            {
                if (v.StartsWith("od:")) return oneDriveRoot == null ? null : OneDrive.ToLocal(oneDriveRoot, v.Substring(3));
                return v;
            }
            return Default(p, labLocal);
        }

        /// <summary>Next to The Lab: &lt;parent&gt;\The File Cabinet\&lt;Ideas|Notes|Lists&gt;, &lt;parent&gt;\The Warehouse.</summary>
        public static string Default(Place p, string labLocal)
        {
            if (string.IsNullOrEmpty(labLocal)) return null;
            var parent = Path.GetDirectoryName(labLocal.TrimEnd('\\', '/'));
            if (parent == null) return null;
            if (p == Place.Warehouse) return Path.Combine(parent, "The Warehouse");
            if (p == Place.Files) return Path.Combine(parent, "The File Cabinet");   // 2.16: Codex → Files, the Codex folder itself by default
            return Path.Combine(parent, "The File Cabinet", p.ToString());
        }

        /// <summary>The value to store for a chosen folder: OneDrive-relative when it's inside OneDrive.</summary>
        public static string ToStored(string local, string oneDriveRoot)
        {
            if (oneDriveRoot != null && OneDrive.ToRel(local, oneDriveRoot) is string rel && rel != "") return "od:" + rel;
            return local;
        }
    }
}
