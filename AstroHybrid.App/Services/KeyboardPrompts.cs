using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace AstroHybrid.App.Services
{
    // Keyboard button prompts. For each of the game's button textures (data/prein/ui/gfx/*.gnfp) the
    // launcher draws a version with the bound key in the badge: the PlayStation symbol is erased and
    // inpainted from the badge, and the shoulder buttons' shields become the round badge of the same
    // family, so every prompt looks like the game's own. Build\RunHybrid\prompts.bin holds the original
    // and the keyboard bytes of each texture; Kyty (Source/kyty-hybrid/0099) recognises the textures as
    // they are uploaded and keeps the version for the device used last in guest memory.
    // The texture layout, glyph finding, inpainting and BC7 encoder follow PR
    // imnotsharingmyname/pcportastrobot#422 (saulob).
    internal static class KeyboardPrompts
    {
        public const string FileName = "prompts.bin";
        private const string Folder = "data/prein/ui/gfx/";
        private const int Header = 0x10000;
        private const int Payload = 0x10000;
        private const int Side = 256; // the payload decoded as one 256x256 BC7 image holds the 128x128 mip chain
        private const uint Magic = 0x50424841; // "AHBP"
        private const uint Version = 1;

        // texture -> pad control, and for shoulder buttons the round texture of the same family.
        private static readonly (string Name, string Control, string? RoundFrom)[] Assets =
        {
            ("ui_buuton_ps5_cross.gnfp", "Cross", null), ("nx_ui_btn_shapes_cross.gnfp", "Cross", null),
            ("nx_ui_btn_shapes_cross_2.gnfp", "Cross", null), ("ui_buuton_1.gnfp", "Cross", null),
            ("ui_buuton_2.gnfp", "Cross", null), ("ui_buuton_3.gnfp", "Cross", null), ("ui_buuton_4.gnfp", "Cross", null),
            ("ui_buuton_ps5_circle.gnfp", "Circle", null), ("nx_ui_btn_shapes_circle.gnfp", "Circle", null),
            ("nx_ui_btn_shapes_circle_2.gnfp", "Circle", null),
            ("ui_buuton_ps5_square.gnfp", "Square", null), ("nx_ui_btn_shapes_square.gnfp", "Square", null),
            ("ui_buuton_ps5_triangle.gnfp", "Triangle", null), ("nx_ui_btn_shapes_tri.gnfp", "Triangle", null),
            ("ui_buuton_ps5_l2.gnfp", "L2", "ui_buuton_ps5_cross.gnfp"), ("nx_ui_btn_basic_07.gnfp", "L2", "ui_buuton_ps5_cross.gnfp"),
            ("ui_buuton_ps5_r2.gnfp", "R2", "ui_buuton_ps5_cross.gnfp"), ("ui_buuton_1_r2.gnfp", "R2", "ui_buuton_1.gnfp"),
            ("ui_buuton_2_r2.gnfp", "R2", "ui_buuton_2.gnfp"), ("ui_buuton_3_r2.gnfp", "R2", "ui_buuton_3.gnfp"),
            ("ui_buuton_4_r2.gnfp", "R2", "ui_buuton_4.gnfp"), ("nx_ui_btn_basic_06.gnfp", "R2", "ui_buuton_ps5_cross.gnfp"),
            ("nx_ui_btn_basic_06_3.gnfp", "R2", "ui_buuton_ps5_cross.gnfp"),
            ("nx_ui_btn_basic_08.gnfp", "R1", "ui_buuton_ps5_cross.gnfp"), ("nx_ui_btn_basic_09.gnfp", "L1", "ui_buuton_ps5_cross.gnfp"),
        };

        /// Writes runHybrid\prompts.bin for the bindings (KeyBindings.Effective). readGameFile reads a game
        /// path such as "data/prein/ui/gfx/x.gnfp" from the player's own dump. Returns the textures written;
        /// 0 (and no file) when the game's textures are not found.
        public static int WriteTable(string runHybrid, Func<string, byte[]?> readGameFile,
            IReadOnlyDictionary<string, string?[]> bindings, Action<string>? log = null)
        {
            var path = Path.Combine(runHybrid, FileName);
            var sources = new Dictionary<string, byte[]>();
            byte[]? Source(string name)
            {
                if (sources.TryGetValue(name, out var cached)) return cached;
                var bytes = readGameFile(Folder + name);
                if (bytes == null || bytes.Length != Header + Payload) return null;
                return sources[name] = bytes;
            }

            var entries = new List<(byte[] Original, byte[] Keyboard)>();
            foreach (var (name, control, roundFrom) in Assets)
            {
                var source = Source(name);
                var key = bindings.TryGetValue(control, out var keys) ? keys.FirstOrDefault(k => k != null) : null;
                if (source == null || key == null) continue; // not in this game version, or no key bound
                var template = roundFrom != null ? Source(roundFrom) : null;
                if (roundFrom != null && template == null) continue;
                var original = new byte[Payload];
                Buffer.BlockCopy(source, Header, original, 0, Payload);
                entries.Add((original, Draw(original, Label(key), template)));
            }

            if (entries.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                log?.Invoke("button prompts: the game's button textures were not found; keeping them as they are");
                return 0;
            }
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write(Magic);
                file.Write(Version);
                file.Write((uint)entries.Count);
                file.Write((uint)Payload);
                foreach (var (original, keyboard) in entries)
                {
                    file.Write(original);
                    file.Write(keyboard);
                }
            }
            return entries.Count;
        }

        /// The text drawn for a binding (KeyBindings key names); "mouse:..." draws a mouse.
        public static string Label(string key)
        {
            switch (key)
            {
                case "Mouse:Left": return "mouse:left";
                case "Mouse:Right": return "mouse:right";
                case "Mouse:Middle": case "Mouse:X1": case "Mouse:X2": return "mouse:";
                case "Return": return "Enter";
                case "Escape": return "Esc";
                case "Left Ctrl": return "Ctrl";
                case "Left Shift": return "Shift";
                case "Left Alt": return "Alt";
                case "Backspace": return "Bksp";
                case "CapsLock": return "Caps";
                case "PageUp": return "PgUp";
                case "PageDown": return "PgDn";
                case "Insert": return "Ins";
                case "Delete": return "Del";
                default: return key.StartsWith("Keypad ", StringComparison.Ordinal) ? "Num" + key.Substring(7) : key;
            }
        }

        /// The keyboard version of one texture payload (PS5 tiled BC7), the bound key drawn as label.
        public static byte[] Draw(byte[] payload, string label, byte[]? roundTemplateFile)
        {
            var linear = Deswizzle(payload);
            var before = Decode(linear);
            var rgba = (byte[])before.Clone();
            if (roundTemplateFile != null)
            {
                var templatePayload = new byte[Payload];
                Buffer.BlockCopy(roundTemplateFile, Header, templatePayload, 0, Payload);
                var template = RoundTemplate(Decode(Deswizzle(templatePayload)));
                foreach (var box in MakeRound(rgba, template)) WriteLabel(rgba, box, label, template.Fg);
            }
            else
            {
                var badges = EraseBadges(rgba);
                if (badges.Count == 0) return (byte[])payload.Clone();
                var fg = badges.Select(b => b.Fg).OrderByDescending(c => c[0] + c[1] + c[2]).First();
                foreach (var (box, _) in badges) WriteLabel(rgba, box, label, fg);
            }
            EncodeChanged(linear, before, rgba);
            return Swizzle(linear);
        }

        // ---------------------------------------------------------------- PS5 tiling and BC7 blocks

        private static int Thin64K(int x, int y)
        {
            int o = 0;
            o ^= (x << 6) & 0xC0; o ^= (x << 7) & 0x200; o ^= (x << 8) & 0x800; o ^= (x << 9) & 0x2000; o ^= (x << 10) & 0x8000;
            o ^= (y << 4) & 0x30; o ^= (y << 6) & 0x100; o ^= (y << 7) & 0x400; o ^= (y << 8) & 0x1000; o ^= (y << 9) & 0x4000;
            return o;
        }

        public static byte[] Deswizzle(byte[] tiled)
        {
            const int blocks = Side / 4;
            var linear = new byte[blocks * blocks * 16];
            for (int y = 0; y < blocks; y++)
                for (int x = 0; x < blocks; x++)
                    Buffer.BlockCopy(tiled, Thin64K(x, y), linear, (y * blocks + x) * 16, 16);
            return linear;
        }

        public static byte[] Swizzle(byte[] linear)
        {
            const int blocks = Side / 4;
            var tiled = new byte[Payload];
            for (int y = 0; y < blocks; y++)
                for (int x = 0; x < blocks; x++)
                    Buffer.BlockCopy(linear, (y * blocks + x) * 16, tiled, Thin64K(x, y), 16);
            return tiled;
        }

        public static byte[] Decode(byte[] linear)
        {
            const int blocks = Side / 4;
            var rgba = new byte[Side * Side * 4];
            var px = new byte[64];
            for (int b = 0; b < blocks * blocks; b++)
            {
                Bc7.DecodeBlock(linear, b * 16, px);
                int bx = b % blocks * 4, by = b / blocks * 4;
                for (int i = 0; i < 16; i++)
                    Buffer.BlockCopy(px, i * 4, rgba, ((by + i / 4) * Side + bx + i % 4) * 4, 4);
            }
            return rgba;
        }

        // Re-encodes only the blocks whose pixels changed, so the rest keep the game's own encoding.
        private static void EncodeChanged(byte[] linear, byte[] before, byte[] after)
        {
            const int blocks = Side / 4;
            var px = new byte[64];
            for (int b = 0; b < blocks * blocks; b++)
            {
                int bx = b % blocks * 4, by = b / blocks * 4;
                bool changed = false;
                for (int i = 0; i < 16; i++)
                {
                    int o = ((by + i / 4) * Side + bx + i % 4) * 4;
                    Buffer.BlockCopy(after, o, px, i * 4, 4);
                    changed |= after[o] != before[o] || after[o + 1] != before[o + 1] || after[o + 2] != before[o + 2] || after[o + 3] != before[o + 3];
                }
                if (changed) Bc7.EncodeBlockMode6(px, linear, b * 16);
            }
        }

        // ---------------------------------------------------------------- badges

        private struct Box
        {
            public int X0, Y0, X1, Y1;
            public Box(int x0, int y0, int x1, int y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
            public int W => X1 - X0 + 1;
            public int H => Y1 - Y0 + 1;
        }

        // 4-connected components of a mask (w x h); returns labels (0 = none) and the component count.
        private static int[] Components(bool[] mask, int w, int h, out int count)
        {
            var labels = new int[w * h];
            int current = 0;
            var stack = new Stack<int>();
            for (int start = 0; start < w * h; start++)
            {
                if (!mask[start] || labels[start] != 0) continue;
                labels[start] = ++current;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int p = stack.Pop(), x = p % w, y = p / w;
                    void Visit(int nx, int ny)
                    {
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) return;
                        int q = ny * w + nx;
                        if (mask[q] && labels[q] == 0)
                        {
                            labels[q] = current;
                            stack.Push(q);
                        }
                    }
                    Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
                }
            }
            count = current;
            return labels;
        }

        private static List<(int Area, Box Box, int Label)> Boxes(int[] labels, int count, int w, int minArea)
        {
            var area = new int[count + 1];
            var x0 = Enumerable.Repeat(int.MaxValue, count + 1).ToArray();
            var y0 = Enumerable.Repeat(int.MaxValue, count + 1).ToArray();
            var x1 = new int[count + 1];
            var y1 = new int[count + 1];
            for (int p = 0; p < labels.Length; p++)
            {
                int l = labels[p];
                if (l == 0) continue;
                int x = p % w, y = p / w;
                area[l]++;
                x0[l] = Math.Min(x0[l], x); y0[l] = Math.Min(y0[l], y);
                x1[l] = Math.Max(x1[l], x); y1[l] = Math.Max(y1[l], y);
            }
            var boxes = new List<(int Area, Box Box, int Label)>();
            for (int l = 1; l <= count; l++)
                if (area[l] >= minArea) boxes.Add((area[l], new Box(x0[l], y0[l], x1[l], y1[l]), l));
            return boxes.OrderByDescending(b => b.Area).ThenByDescending(b => b.Box.X0).ThenByDescending(b => b.Box.Y0).ToList();
        }

        // The (up to three) badges of a texture: its opaque shapes, largest first, one per mip level.
        private static List<Box> Badges(byte[] rgba)
        {
            var solid = new bool[Side * Side];
            for (int p = 0; p < solid.Length; p++) solid[p] = rgba[p * 4 + 3] > 200;
            var labels = Components(solid, Side, Side, out int count);
            var selected = new List<Box>();
            foreach (var (_, box, _) in Boxes(labels, count, Side, 80))
            {
                double cx = (box.X0 + box.X1) / 2.0, cy = (box.Y0 + box.Y1) / 2.0;
                if (selected.Any(s => s.X0 <= cx && cx <= s.X1 && s.Y0 <= cy && cy <= s.Y1)) continue;
                selected.Add(box);
                if (selected.Count == 3) break;
            }
            return selected;
        }

        private static double Radius(int x, int y, int w, int h)
        {
            double hx = Math.Max((w - 1) / 2.0, 1), hy = Math.Max((h - 1) / 2.0, 1);
            double dx = (x - (w - 1) / 2.0) / hx, dy = (y - (h - 1) / 2.0) / hy;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static byte Median(List<byte> values)
        {
            values.Sort();
            int n = values.Count;
            return n % 2 == 1 ? values[n / 2] : (byte)((values[n / 2 - 1] + values[n / 2]) / 2.0);
        }

        // Erases the symbol of every round badge in place (the disk refilled from its own rim by
        // inpainting); returns each badge and its symbol colour, largest first.
        private static List<(Box Box, byte[] Fg)> EraseBadges(byte[] rgba)
        {
            var result = new List<(Box, byte[])>();
            foreach (var box in Badges(rgba))
            {
                int w = box.W, h = box.H;
                var solid = new bool[w * h];
                var disk = new bool[w * h];
                var rgb = new double[w * h, 3];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x, o = ((box.Y0 + y) * Side + box.X0 + x) * 4;
                        solid[p] = rgba[o + 3] > 200;
                        disk[p] = solid[p] && Radius(x, y, w, h) < 0.88;
                        for (int c = 0; c < 3; c++) rgb[p, c] = rgba[o + c];
                    }
                var background = Inpaint(rgb, disk, w, h);
                var ink = new bool[w * h];
                for (int p = 0; p < w * h; p++)
                {
                    double diff = Math.Abs(rgb[p, 0] - background[p, 0]) + Math.Abs(rgb[p, 1] - background[p, 1]) + Math.Abs(rgb[p, 2] - background[p, 2]);
                    ink[p] = disk[p] && diff > 100;
                }
                var keep = Keep(ink, w, h, 6);
                if (keep.Count(k => k) < 8)
                {
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++) ink[y * w + x] = solid[y * w + x] && Radius(x, y, w, h) < 0.7;
                    keep = Keep(ink, w, h, 4);
                    if (keep.Count(k => k) < 4) continue;
                }
                var fg = new byte[3];
                for (int c = 0; c < 3; c++)
                {
                    var values = new List<byte>();
                    for (int p = 0; p < w * h; p++) if (keep[p]) values.Add((byte)rgb[p, c]);
                    fg[c] = Median(values);
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x, o = ((box.Y0 + y) * Side + box.X0 + x) * 4;
                        if (!disk[p]) continue;
                        for (int c = 0; c < 3; c++) rgba[o + c] = (byte)Math.Max(0, Math.Min(255, background[p, c]));
                        rgba[o + 3] = 255;
                    }
                result.Add((box, fg));
            }
            return result;
        }

        private static bool[] Keep(bool[] ink, int w, int h, int minArea)
        {
            var labels = Components(ink, w, h, out int count);
            var keepLabel = new bool[count + 1];
            foreach (var (_, _, label) in Boxes(labels, count, w, minArea)) keepLabel[label] = true;
            return labels.Select(l => keepLabel[l]).ToArray();
        }

        // Fills the masked pixels from their surroundings: the median colour first, then 200 rounds of
        // averaging the four neighbours (wrapping at the edges, as numpy.roll does).
        private static double[,] Inpaint(double[,] rgb, bool[] mask, int w, int h)
        {
            var output = (double[,])rgb.Clone();
            for (int c = 0; c < 3; c++)
            {
                var values = new List<byte>();
                for (int p = 0; p < w * h; p++) if (!mask[p]) values.Add((byte)rgb[p, c]);
                if (values.Count == 0) continue;
                byte median = Median(values);
                for (int p = 0; p < w * h; p++) if (mask[p]) output[p, c] = median;
            }
            var next = new double[w * h, 3];
            for (int iteration = 0; iteration < 200; iteration++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x;
                        if (!mask[p]) continue;
                        int up = ((y + h - 1) % h) * w + x, down = ((y + 1) % h) * w + x;
                        int left = y * w + (x + w - 1) % w, right = y * w + (x + 1) % w;
                        for (int c = 0; c < 3; c++)
                            next[p, c] = (output[up, c] + output[down, c] + output[left, c] + output[right, c]) * 0.25;
                    }
                for (int p = 0; p < w * h; p++)
                    if (mask[p]) for (int c = 0; c < 3; c++) output[p, c] = next[p, c];
            }
            return output;
        }

        // ---------------------------------------------------------------- round badges for shoulder buttons

        private sealed class Template
        {
            public byte[] Crop = Array.Empty<byte>();
            public int Width, Height, Solid;
            public byte[] Fg = { 255, 255, 255 };
        }

        // The largest badge of a round texture with its symbol erased, with the soft shadow around it.
        private static Template RoundTemplate(byte[] rgba)
        {
            var badges = EraseBadges(rgba);
            var (box, fg) = badges[0];
            int m = (int)Math.Round(box.W * 0.14);
            int x0 = Math.Max(0, box.X0 - m), y0 = Math.Max(0, box.Y0 - m);
            int x1 = Math.Min(Side - 1, box.X1 + m), y1 = Math.Min(Side - 1, box.Y1 + m);
            var t = new Template { Width = x1 - x0 + 1, Height = y1 - y0 + 1, Solid = box.W, Fg = fg };
            t.Crop = new byte[t.Width * t.Height * 4];
            for (int y = 0; y < t.Height; y++)
                Buffer.BlockCopy(rgba, ((y0 + y) * Side + x0) * 4, t.Crop, y * t.Width * 4, t.Width * 4);
            return t;
        }

        // Replaces every shield with the template badge, as large as the shield's smaller side, centred
        // where the shield was; returns the new badges.
        private static List<Box> MakeRound(byte[] rgba, Template template)
        {
            var result = new List<Box>();
            foreach (var b in Badges(rgba))
            {
                int m = (int)Math.Round(Math.Max(b.W, b.H) * 0.16);
                for (int y = Math.Max(0, b.Y0 - m); y <= Math.Min(Side - 1, b.Y1 + m); y++)
                    Array.Clear(rgba, (y * Side + Math.Max(0, b.X0 - m)) * 4, (Math.Min(Side - 1, b.X1 + m) - Math.Max(0, b.X0 - m) + 1) * 4);
                int d = Math.Min(b.W, b.H);
                double scale = (double)d / template.Solid;
                int sw = Math.Max(2, (int)Math.Round(template.Width * scale)), sh = Math.Max(2, (int)Math.Round(template.Height * scale));
                var badge = Resize(template.Crop, template.Width, template.Height, sw, sh);
                double cx = (b.X0 + b.X1) / 2.0, cy = (b.Y0 + b.Y1) / 2.0;
                int px = (int)Math.Round(cx - sw / 2.0), py = (int)Math.Round(cy - sh / 2.0);
                for (int y = 0; y < sh; y++)
                    for (int x = 0; x < sw; x++)
                    {
                        int tx = px + x, ty = py + y;
                        if (tx < 0 || ty < 0 || tx >= Side || ty >= Side) continue;
                        int s = (y * sw + x) * 4, o = (ty * Side + tx) * 4;
                        double a = badge[s + 3] / 255.0;
                        for (int c = 0; c < 3; c++) rgba[o + c] = (byte)(badge[s + c] * a + rgba[o + c] * (1 - a));
                        rgba[o + 3] = Math.Max(rgba[o + 3], badge[s + 3]);
                    }
                double r = d / 2.0;
                result.Add(new Box((int)Math.Round(cx - r), (int)Math.Round(cy - r), (int)Math.Round(cx + r) - 1, (int)Math.Round(cy + r) - 1));
            }
            return result;
        }

        // ---------------------------------------------------------------- drawing (GDI+)

        private static readonly Lazy<FontFamily> Font = new Lazy<FontFamily>(LoadFont);
        private static PrivateFontCollection? _fonts;

        // Selawik Bold (SIL OFL, AstroHybrid.App.Avalonia/Assets/Fonts), embedded so the prompts look the
        // same on every PC.
        private static FontFamily LoadFont()
        {
            using var stream = typeof(KeyboardPrompts).Assembly.GetManifestResourceStream("AstroHybrid.App.Resources.selawkb.ttf");
            if (stream == null) return FontFamily.GenericSansSerif;
            var bytes = new byte[stream.Length];
            stream.Read(bytes, 0, bytes.Length);
            var memory = Marshal.AllocCoTaskMem(bytes.Length); // kept for the process: GDI+ reads it later
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            _fonts = new PrivateFontCollection();
            _fonts.AddMemoryFont(memory, bytes.Length);
            return _fonts.Families[0];
        }

        // Draws the key in the middle of the badge, sized to it: one letter fills more of it than a word.
        private static void WriteLabel(byte[] rgba, Box box, string label, byte[] fg)
        {
            double cx = (box.X0 + box.X1) / 2.0, cy = (box.Y0 + box.Y1) / 2.0;
            int d = Math.Min(box.W, box.H), w, h;
            if (label.StartsWith("mouse:", StringComparison.Ordinal)) w = h = Math.Max(4, (int)Math.Round(d * 0.56));
            else if (label.Length == 1) w = h = Math.Max(4, (int)Math.Round(d * 0.5));
            else { w = Math.Max(4, (int)Math.Round(d * 0.7)); h = Math.Max(4, (int)Math.Round(d * 0.34)); }
            int lx = Math.Max(0, Math.Min((int)Math.Round(cx - w / 2.0), Side - w));
            int ly = Math.Max(0, Math.Min((int)Math.Round(cy - h / 2.0), Side - h));
            var mask = label.StartsWith("mouse:", StringComparison.Ordinal) ? MouseMask(w, h, label.Substring(6)) : TextMask(w, h, label);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double a = mask[y * w + x] / 255.0;
                    if (a <= 0) continue;
                    int o = ((ly + y) * Side + lx + x) * 4;
                    for (int c = 0; c < 3; c++) rgba[o + c] = (byte)(rgba[o + c] * (1 - a) + fg[c] * a);
                    rgba[o + 3] = Math.Max(rgba[o + 3], mask[y * w + x]);
                }
        }

        private static byte[] Render(int w, int h, Action<Graphics> draw)
        {
            using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Black);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                draw(g);
            }
            var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bgra = new byte[w * h * 4];
            for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bgra, y * w * 4, w * 4);
            bitmap.UnlockBits(data);
            var mask = new byte[w * h];
            for (int p = 0; p < mask.Length; p++) mask[p] = bgra[p * 4 + 2];
            return mask;
        }

        // The text, as large as fits the box, centred on its ink.
        private static byte[] TextMask(int w, int h, string text) => Render(w, h, g =>
        {
            for (int size = Math.Max(6, h * 2); size > 3; size--)
            {
                using var path = new GraphicsPath();
                path.AddString(text, Font.Value, (int)FontStyle.Regular, size, new PointF(0, 0), StringFormat.GenericTypographic);
                var bounds = path.GetBounds();
                if (bounds.Width > w || bounds.Height > h) continue;
                using var move = new Matrix();
                move.Translate((w - bounds.Width) / 2f - bounds.X, (h - bounds.Height) / 2f - bounds.Y);
                path.Transform(move);
                g.FillPath(Brushes.White, path);
                return;
            }
        });

        // A mouse outline with the pressed button filled.
        private static byte[] MouseMask(int w, int h, string button) => Render(w, h, g =>
        {
            float bh = h * 0.96f, bw = Math.Min(w * 0.96f, bh * 0.66f);
            float x0 = (w - bw) / 2, y0 = (h - bh) / 2;
            float line = Math.Max(1f, (float)Math.Round(Math.Min(bw, bh) / 9));
            using var body = new GraphicsPath();
            float r = bw / 2;
            body.AddArc(x0, y0, bw, bw, 180, 180);
            body.AddLine(x0 + bw, y0 + r, x0 + bw, y0 + bh - r);
            body.AddArc(x0, y0 + bh - bw, bw, bw, 0, 180);
            body.CloseFigure();
            float split = y0 + bh * 0.42f, mid = x0 + bw / 2;
            if (button == "left" || button == "right")
            {
                g.SetClip(body);
                g.FillRectangle(Brushes.White, button == "left" ? new RectangleF(x0, y0, mid - x0, split - y0) : new RectangleF(mid, y0, x0 + bw - mid, split - y0));
                g.ResetClip();
            }
            using var pen = new Pen(Color.White, line);
            g.DrawPath(pen, body);
            g.DrawLine(pen, x0, split, x0 + bw, split);
            g.DrawLine(pen, mid, y0, mid, split);
        });

        // Resizes RGBA with premultiplied alpha, so the transparent edge does not darken the badge's rim.
        private static byte[] Resize(byte[] rgba, int w, int h, int newW, int newH)
        {
            using var source = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var data = source.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            var bgra = new byte[w * h * 4];
            for (int p = 0; p < w * h; p++)
            {
                int a = rgba[p * 4 + 3];
                bgra[p * 4] = (byte)(rgba[p * 4 + 2] * a / 255);
                bgra[p * 4 + 1] = (byte)(rgba[p * 4 + 1] * a / 255);
                bgra[p * 4 + 2] = (byte)(rgba[p * 4] * a / 255);
                bgra[p * 4 + 3] = (byte)a;
            }
            for (int y = 0; y < h; y++) Marshal.Copy(bgra, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
            source.UnlockBits(data);
            using var target = new Bitmap(newW, newH, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(target))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using var wrap = new ImageAttributes();
                wrap.SetWrapMode(WrapMode.TileFlipXY); // no dark seam from outside the source
                g.DrawImage(source, new Rectangle(0, 0, newW, newH), 0, 0, w, h, GraphicsUnit.Pixel, wrap);
            }
            var outData = target.LockBits(new Rectangle(0, 0, newW, newH), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            var outBgra = new byte[newW * newH * 4];
            for (int y = 0; y < newH; y++) Marshal.Copy(outData.Scan0 + y * outData.Stride, outBgra, y * newW * 4, newW * 4);
            target.UnlockBits(outData);
            var result = new byte[newW * newH * 4];
            for (int p = 0; p < newW * newH; p++)
            {
                int a = outBgra[p * 4 + 3];
                result[p * 4 + 3] = (byte)a;
                if (a == 0) continue;
                result[p * 4] = (byte)Math.Min(255, outBgra[p * 4 + 2] * 255 / a);
                result[p * 4 + 1] = (byte)Math.Min(255, outBgra[p * 4 + 1] * 255 / a);
                result[p * 4 + 2] = (byte)Math.Min(255, outBgra[p * 4] * 255 / a);
            }
            return result;
        }
    }
}
