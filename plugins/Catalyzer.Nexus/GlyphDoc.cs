using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Catalyzer.Sdk;
using Nexus.UI.Wpf;

namespace Catalyzer.Nexus
{
    /// <summary>
    /// API 7: Glyph inside Atlas. Notes open as pages (lists, tables, pictures), other text with syntax colours, PDFs
    /// read only, through the kit's GlyphEditor (Nexus.Kit 1.4.0). Catalyzer never references Nexus: it only sees
    /// <see cref="IDocEditor"/>.
    /// </summary>
    internal sealed class GlyphDoc : IDocEditor
    {
        private static readonly string[] Text =
        {
            ".md", ".markdown", ".mdown", ".mkd", ".txt", ".log", ".json", ".xml", ".yml", ".yaml", ".ini", ".cfg", ".conf", ".config",
            ".csv", ".tsv", ".ps1", ".psm1", ".cmd", ".bat", ".cs", ".js", ".ts", ".py", ".html", ".css", ".sql", ".gitignore",
        };

        public static bool Handles(string path)
        {
            var ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return ext == ".pdf" || Array.IndexOf(Text, ext) >= 0;
        }

        public static DocEditorProvider Provider() => new DocEditorProvider
        {
            Name = "Glyph",
            Handles = Handles,
            ReadOnly = GlyphEditor.IsPdfPath,
            Create = () => new GlyphDoc(),
        };

        /// <summary>API 8: a Glyph window for the file (only on hosts that know PopOut: its own method, never JITted on older ones).</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void AddPopOut(DocEditorProvider p) => p.PopOut = f => NexusPublicApi.OpenInGlyph(f);

        private readonly GlyphEditor _g = new GlyphEditor();

        public GlyphDoc()
        {
            _g.Look.FontPx = 14; _g.Look.PagePx = 15; _g.Look.LineNumbers = true; _g.Look.Wrap = true;
            _g.DirtyChanged += () => Changed?.Invoke();
            _g.ModeChanged += () => Changed?.Invoke();
            _g.Notice += m => Notice?.Invoke(m);
        }

        public FrameworkElement View => _g;
        public bool IsDirty => _g.IsDirty;
        public bool IsReadOnly => _g.IsPdf;
        public string Mode => _g.IsPdf ? "PDF" : _g.PageMode ? "PAGE" : _g.CanPage ? "MARKDOWN  ·  RAW" : _g.SyntaxName;
        public event Action Changed;
        public event Action<string> Notice;

        public void Load(string path) { _g.Load(path); Changed?.Invoke(); }

        public void Save()
        {
            if (_g.IsPdf) return;
            _g.Save();
            Changed?.Invoke();
        }

        public void SetLook(Func<Color> ink, Func<Color> accent, Func<Color> select, Func<Color> faint)
        {
            _g.Look.Ink = ink; _g.Look.Glow = accent; _g.Look.Select = select; _g.Look.Faint = faint;
            _g.ApplyLook();
        }

        public void FocusIn() => _g.FocusText();

        public void Close() { try { _g.ClosePdf(); } catch { } }
    }
}
