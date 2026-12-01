using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Catalyzer.Cabinet
{
    /// <summary>
    /// Which backup copies to keep (2.6.0): the classic grandfather–father–son rotation backup systems have used for
    /// decades, in Aaron's words: "at least one per year that never goes away, the beginning and end of each year, one a
    /// month, one a week if it's serious; roll off weeks from older months, then months from older years". Pure logic,
    /// no files: give it the copies and a policy, get back what stays (and why) and what goes.
    /// </summary>
    public static class Rotation
    {
        public enum Every { Day, Week, Month }

        public sealed class Policy
        {
            public bool On { get; set; } = true;
            /// <summary>How often a new copy is made (an unchanged source gets none, except the first of each year).</summary>
            public Every Make { get; set; } = Every.Week;
            /// <summary>Keep the last copy of each of the last N days / weeks / months (0 = none at that level).</summary>
            public int Days { get; set; }
            public int Weeks { get; set; }
            public int Months { get; set; }
            /// <summary>The first and the last copy of every year, never removed. Always true; here so it shows in Settings.</summary>
            public bool YearsForever { get; set; } = true;
            /// <summary>Most space this kind's copies may take per source, in MB (0 = no limit). Past it, the oldest dailies
            /// go first, then weeklies, then monthlies; yearlies and the newest copy are never removed.</summary>
            public int CapMb { get; set; }
            public Policy Clone() => (Policy)MemberwiseClone();

            /// <summary>The policy in plain words, for Settings.</summary>
            public string Say()
            {
                if (!On) return "OFF";
                var made = Make == Every.Day ? "a copy each day" : Make == Every.Week ? "a copy each week" : "a copy each month";
                var keep = new List<string>();
                if (Days > 0) keep.Add("every day for " + Days + " days");
                if (Weeks > 0) keep.Add("one a week for " + Weeks + " weeks");
                if (Months > 0) keep.Add("one a month for " + (Months % 12 == 0 && Months >= 24 ? Months / 12 + " years" : Months + " months"));
                keep.Add("the first and last of every year, forever");
                return made + " (only when something changed); keeps " + string.Join(", ", keep) + (CapMb > 0 ? "; at most " + (CapMb >= 1024 ? (CapMb / 1024.0).ToString("0.#") + " GB" : CapMb + " MB") + " of copies" : "");
            }
        }

        public sealed class Copy
        {
            public string Path; public DateTime When; public long Bytes;
            public override string ToString() => When.ToString("yyyy-MM-dd HH:mm");
        }

        public sealed class Result
        {
            public List<(Copy copy, string why)> Keep = new List<(Copy, string)>();
            public List<Copy> Remove = new List<Copy>();
            public long KeepBytes => Keep.Sum(k => k.copy.Bytes);
            public long RemoveBytes => Remove.Sum(c => c.Bytes);
        }

        private static int Level(string why) => why.StartsWith("yearly") || why == "newest" ? 3 : why.StartsWith("monthly") ? 2 : why.StartsWith("weekly") ? 1 : 0;

        public static string WeekOf(DateTime d) => ISOWeek.GetYear(d) + "-W" + ISOWeek.GetWeekOfYear(d).ToString("00");

        public static Result Plan(IEnumerable<Copy> copies, Policy p, DateTime now)
        {
            var all = copies.OrderBy(c => c.When).ToList();
            var why = new Dictionary<Copy, string>();
            void Mark(Copy c, string w) { if (c == null) return; if (!why.TryGetValue(c, out var old) || Level(w) > Level(old)) why[c] = w; }
            if (all.Count > 0) Mark(all[^1], "newest");
            foreach (var y in all.GroupBy(c => c.When.Year))
            {
                Mark(y.First(), "yearly (first of " + y.Key + ")");
                Mark(y.Last(), "yearly (last of " + y.Key + ")");
            }
            if (p.Months > 0)
            {
                var from = new DateTime(now.Year, now.Month, 1).AddMonths(-(p.Months - 1));
                foreach (var m in all.Where(c => c.When >= from).GroupBy(c => c.When.ToString("yyyy-MM"))) Mark(m.Last(), "monthly (" + m.Key + ")");
            }
            if (p.Weeks > 0)
            {
                var from = now.Date.AddDays(-7 * p.Weeks);
                foreach (var w in all.Where(c => c.When >= from).GroupBy(c => WeekOf(c.When))) Mark(w.Last(), "weekly (" + w.Key + ")");
            }
            if (p.Days > 0)
            {
                var from = now.Date.AddDays(-(p.Days - 1));
                foreach (var d in all.Where(c => c.When >= from).GroupBy(c => c.When.Date)) Mark(d.Last(), "daily (" + d.Key.ToString("yyyy-MM-dd") + ")");
            }
            var r = new Result();
            foreach (var c in all) if (why.TryGetValue(c, out var w)) r.Keep.Add((c, w)); else r.Remove.Add(c);
            // the space limit: drop the oldest of the lowest level first; yearlies and the newest always stay
            if (p.CapMb > 0)
            {
                long cap = (long)p.CapMb << 20;
                foreach (var level in new[] { 0, 1, 2 })
                    foreach (var k in r.Keep.Where(k => Level(k.why) == level).OrderBy(k => k.copy.When).ToList())
                    {
                        if (r.KeepBytes <= cap) break;
                        r.Keep.Remove(k); r.Remove.Add(k.copy);
                    }
            }
            r.Keep = r.Keep.OrderByDescending(k => k.copy.When).ToList();
            r.Remove = r.Remove.OrderBy(c => c.When).ToList();
            return r;
        }

        /// <summary>Is a new copy due? None yet this day / week / month (by the policy), or none yet this year.</summary>
        public static bool Due(IEnumerable<Copy> copies, Policy p, DateTime now)
        {
            if (!p.On) return false;
            var last = copies.OrderBy(c => c.When).LastOrDefault();
            if (last == null || last.When.Year != now.Year) return true;
            return p.Make switch
            {
                Every.Day => last.When.Date != now.Date,
                Every.Week => WeekOf(last.When) != WeekOf(now),
                _ => last.When.Year != now.Year || last.When.Month != now.Month,
            };
        }

        /// <summary>A copy made in a new year when nothing changed still counts: the first of each year is never skipped.</summary>
        public static bool FirstOfYear(IEnumerable<Copy> copies, DateTime now) => !copies.Any(c => c.When.Year == now.Year);

        /// <summary>Aaron's defaults (2026-12-01).</summary>
        public static Dictionary<string, Policy> Defaults() => new Dictionary<string, Policy>
        {
            ["writing"] = new Policy { Make = Every.Week, Weeks = 12, Months = 36 },
            ["history"] = new Policy { Make = Every.Day, Days = 14, Weeks = 8, Months = 24 },
            ["projects"] = new Policy { Make = Every.Month, Months = 6, CapMb = 4096 },
            ["warehouse"] = new Policy { On = false, Make = Every.Month, Months = 3 },
        };
    }
}
