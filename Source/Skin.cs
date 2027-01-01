using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace SBAB
{
    internal sealed class Skin
    {
        internal static readonly Skin[] Choices =
        {
            new Skin("Graphite", 0x15191f, 0x222831, 0x191e26, 0xf2f4f7, 0xb4bbc7, 0xa6c6ff, 0x3e4b60, 0x7bd6d0),
            new Skin("Gold Amber", 0x211a12, 0x31261a, 0x282014, 0xfff6e7, 0xd4c3a6, 0xffce76, 0x725b3d, 0x82cae0),
            new Skin("Red", 0x22171b, 0x34232a, 0x2b1e24, 0xfff2f4, 0xd6b7bf, 0xffa4a9, 0x74515c, 0x9cbefb),
            // Chrome-inspired dark steel panels with high-contrast neon accents.
            new Skin("Chrome Cyan", 0x12171b, 0x29343b, 0x192229, 0xe8f5f7, 0xa8bcc3, 0x4af8ff, 0x586c75, 0x76ffc4),
            new Skin("Chrome Magenta", 0x181520, 0x302b3b, 0x211b2b, 0xf6eff8, 0xc1b5ce, 0xff60d4, 0x675b79, 0x76f4ff),
            new Skin("Chrome Lime", 0x161b19, 0x2c3631, 0x1c2720, 0xeff6ef, 0xb9c9bb, 0xb5ff52, 0x5a7063, 0x6df0c8),
            // Understated alternatives with softer, less saturated accents.
            new Skin("Slate", 0x20262c, 0x2d353d, 0x252c33, 0xe2e8ee, 0xb3bdc6, 0xa9c4d3, 0x53616c, 0x9fb9ab),
            new Skin("Warm Stone", 0x24221f, 0x34312d, 0x2b2825, 0xeee8df, 0xc9beb3, 0xd7c2a6, 0x645d54, 0xb0c3af)
        };

        internal readonly string Name;
        internal readonly Color Window, Panel, Plot, Text, Muted, Accent, Border, Spectrum;
        internal static readonly Color Warning = Color.FromArgb(255, 193, 124);

        private Skin(string name, int window, int panel, int plot, int text, int muted, int accent, int border, int spectrum)
        {
            Name = name;
            Window = Rgb(window);
            Panel = Rgb(panel);
            Plot = Rgb(plot);
            Text = Rgb(text);
            Muted = Rgb(muted);
            Accent = Rgb(accent);
            Border = Rgb(border);
            Spectrum = Rgb(spectrum);
        }

        internal static Skin Load(string path)
        {
            try
            {
                if (File.Exists(path)) return Find(File.ReadAllText(path).Trim());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Choices[0];
        }

        internal static Skin Find(string name)
        {
            return Choices.FirstOrDefault(skin => string.Equals(skin.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Choices[0];
        }

        private static Color Rgb(int value) { return Color.FromArgb(unchecked((int)0xff000000) | value); }

        public override string ToString() { return Name; }
    }
}
