using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Original, code-drawn console-style artwork for Systems tiles. Each scene is a simple
    /// stylized shape drawing in the colors of that system family. It uses vector shapes only:
    /// no external images, no copied artwork and no brand logos.
    /// </summary>
    public static class SystemArtwork
    {
        private const double W = 232;
        private const double H = 96;
        private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

        public static ImageSource CreateTileImage(string? systemName)
        {
            string name = (systemName ?? string.Empty).Trim();
            return Cache.GetOrAdd(name.Length == 0 ? "Other" : name, Build);
        }

        private static ImageSource Build(string name)
        {
            var group = new DrawingGroup();
            string key = name.ToLowerInvariant();
            if (key.Contains("playstation 5") || key == "ps5")
                DrawPs5(group);
            else if (key.Contains("playstation 4") || key == "ps4")
                DrawPs4(group);
            else if (key.Contains("playstation 3") || key == "ps3")
                DrawPs3(group);
            else if (key.Contains("playstation 2") || key == "ps2")
                DrawPs2(group);
            else if (key.Contains("playstation portable") || key == "psp")
                DrawPsp(group);
            else if (key.Contains("vita") || key == "psv")
                DrawVita(group);
            else if (key == "playstation" || key.Contains("playstation 1") || key == "ps1" || key == "psx")
                DrawPs1(group);
            else if (key.Contains("xbox series x") || key == "series x" || key == "seriesx" || key == "xsx" || key == "xbox series")
                DrawSeriesX(group);
            else if (key.Contains("xbox series s") || key == "series s" || key == "seriess" || key == "xss")
                DrawSeriesS(group);
            else if (key.Contains("xbox one") || key == "xone" || key == "xb1")
                DrawXboxOne(group);
            else if (key.Contains("xbox 360") || key == "x360")
                DrawXbox360(group);
            else if (key.Contains("xbox"))
                DrawXbox(group);
            else if (key.Contains("switch"))
                DrawSwitch(group);
            else if (key.Contains("wii u"))
                DrawWiiU(group);
            else if (key.Contains("wii"))
                DrawWii(group);
            else if (key.Contains("gamecube") || key == "gc" || key == "ngc")
                DrawGameCube(group);
            else if (key.Contains("snes") || key.Contains("super nintendo"))
                DrawSnes(group);
            else if (key == "nes" || key.Contains("entertainment system"))
                DrawNes(group);
            else if (key.Contains("nintendo 64") || key == "n64")
                DrawN64(group);
            else if (key.Contains("game boy advance") || key == "gba")
                DrawGba(group);
            else if (key.Contains("game boy color") || key == "gbc")
                DrawGbc(group);
            else if (key.Contains("game boy") || key == "gb")
                DrawGameBoy(group);
            else if (key.Contains("3ds"))
                Draw3ds(group);
            else if (key.Contains("nintendo ds") || key == "nds" || key == "ds")
                DrawDs(group);
            else if (key.Contains("dreamcast"))
                DrawDreamcast(group);
            else if (key.Contains("saturn"))
                DrawSaturn(group);
            else if (key.Contains("genesis") || key.Contains("mega drive") || key.Contains("master system"))
                DrawGenesis(group);
            else if (key.Contains("game gear"))
                DrawGameGear(group);
            else if (key.Contains("neo geo"))
                DrawNeoGeo(group);
            else if (key.Contains("atari"))
                DrawAtari(group);
            else if (key.Contains("arcade") || key.Contains("mame") || key.Contains("fnb") || key.Contains("teknoparrot"))
                DrawArcade(group);
            else if (key == "windows" || key == "pc" || key.Contains("windows"))
                DrawWindows(group);
            else
                DrawGeneric(group, key);
            group.Freeze();
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        // ---------------------------------------------------------------- drawing helpers

        private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        private static SolidColorBrush Solid(Color color, byte alpha = 255)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            brush.Freeze();
            return brush;
        }

        private static SolidColorBrush Solid(string hex, byte alpha = 255) => Solid(Hex(hex), alpha);

        private static LinearGradientBrush Linear(Color from, Color to, double angle = 90)
        {
            double radians = angle * Math.PI / 180.0;
            double dx = Math.Cos(radians) / 2.0;
            double dy = Math.Sin(radians) / 2.0;
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0.5 - dx, 0.5 - dy),
                EndPoint = new Point(0.5 + dx, 0.5 + dy)
            };
            brush.GradientStops.Add(new GradientStop(from, 0));
            brush.GradientStops.Add(new GradientStop(to, 1));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush Linear(string fromHex, string toHex, double angle = 90) =>
            Linear(Hex(fromHex), Hex(toHex), angle);

        private static RadialGradientBrush Radial(Color color, byte centerAlpha, byte edgeAlpha)
        {
            var brush = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(centerAlpha, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(edgeAlpha, color.R, color.G, color.B), 1));
            brush.Freeze();
            return brush;
        }

        private static RadialGradientBrush Radial(string centerHex, string edgeHex)
        {
            var center = Hex(centerHex);
            var edge = Hex(edgeHex);
            var brush = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            brush.GradientStops.Add(new GradientStop(center, 0));
            brush.GradientStops.Add(new GradientStop(edge, 1));
            brush.Freeze();
            return brush;
        }

        private static void Add(DrawingGroup group, Geometry geometry, Brush? fill, Brush? stroke = null, double thickness = 1)
        {
            var drawing = new GeometryDrawing { Geometry = geometry };
            if (fill != null) drawing.Brush = fill;
            if (stroke != null)
            {
                drawing.Pen = new Pen(stroke, thickness)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
            }
            group.Children.Add(drawing);
        }

        private static void RRect(DrawingGroup group, double x, double y, double w, double h, double r, Brush fill, Brush? stroke = null, double sw = 1) =>
            Add(group, new RectangleGeometry(new Rect(x, y, w, h), r, r), fill, stroke, sw);

        private static void Oval(DrawingGroup group, double x, double y, double w, double h, Brush fill, Brush? stroke = null, double sw = 1) =>
            Add(group, new EllipseGeometry(new Point(x + w / 2, y + h / 2), w / 2, h / 2), fill, stroke, sw);

        private static void Shape(DrawingGroup group, string data, Brush? fill, Brush? stroke = null, double sw = 1) =>
            Add(group, Geometry.Parse(data), fill, stroke, sw);

        private static void Line(DrawingGroup group, double x1, double y1, double x2, double y2, Brush stroke, double thickness = 1) =>
            Add(group, new LineGeometry(new Point(x1, y1), new Point(x2, y2)), null, stroke, thickness);

        /// <summary>Draws the shared backdrop: gradient wall, colored glow, light sweep and floor shadow.</summary>
        private static void Scene(DrawingGroup group, string topHex, string bottomHex, string glowHex,
            double glowX = 116, double glowY = 46, double glowW = 170, double glowH = 90)
        {
            RRect(group, 0, 0, W, H, 0, Linear(topHex, bottomHex));
            var glow = Hex(glowHex);
            Oval(group, glowX - glowW / 2, glowY - glowH / 2, glowW, glowH, Radial(glow, 150, 0));
            Shape(group, "M 0 0 L 104 0 L 54 96 L 0 96 Z", Solid(Colors.White, 9));
            Oval(group, 44, 82, 144, 14, Solid(Colors.Black, 84));
        }

        // ---------------------------------------------------------------- PlayStation

        private static void DrawPs5(DrawingGroup g)
        {
            Scene(g, "#0C1B3A", "#050912", "#3D7BFF", 116, 50, 190, 100);
            // White outer shell
            RRect(g, 76, 11, 80, 72, 11, Linear("#F8FBFF", "#B5C1D6"));
            RRect(g, 68, 14, 18, 66, 9, Linear("#FFFFFF", "#C3CEDF"));
            RRect(g, 146, 14, 18, 66, 9, Linear("#FFFFFF", "#C3CEDF"));
            // Creases inside the white panels
            RRect(g, 83, 20, 3.5, 54, 1.7, Solid("#98A5BA", 120));
            RRect(g, 145.5, 20, 3.5, 54, 1.7, Solid("#98A5BA", 120));
            // Black center body
            RRect(g, 86, 16, 60, 64, 5, Linear("#1D2536", "#070A11"));
            RRect(g, 92, 20, 48, 22, 3, Solid(Colors.White, 16));
            // Blue light bar and glow
            RRect(g, 109, 18, 10, 60, 5, Solid("#3D8BFF", 55));
            RRect(g, 112.5, 18, 3, 60, 1.5, Solid("#4D9BFF"));
            RRect(g, 96, 58, 40, 2, 1, Solid("#02040A", 200));
            // Disc slot highlight
            RRect(g, 90, 13, 52, 2, 1, Solid(Colors.White, 110));
        }

        private static void DrawPs4(DrawingGroup g)
        {
            Scene(g, "#0B1740", "#04060D", "#2F6BFF", 124, 52, 190, 100);
            // Two stacked slanted layers
            Shape(g, "M 48 47 L 183 33 L 191 50 L 56 64 Z", Linear("#2C3548", "#101624"));
            Shape(g, "M 54 63 L 189 49 L 195 65 L 60 79 Z", Linear("#1B2232", "#070A12"));
            Shape(g, "M 62 43 L 180 31 L 182 34 L 64 46 Z", Solid(Colors.White, 40));
            // Blue light seam between the layers
            Shape(g, "M 52 62 L 190 48 L 191 52 L 53 66 Z", Solid("#3D86FF", 70));
            Shape(g, "M 53 62.5 L 190 48.5 L 190.5 50.5 L 53.5 64.5 Z", Solid("#4D9BFF"));
            // Slots and LED
            RRect(g, 66, 56, 36, 2, 1, Solid("#02050C", 190));
            RRect(g, 142, 50, 36, 2, 1, Solid("#02050C", 190));
            Oval(g, 174, 58, 3, 3, Solid("#6BB3FF"));
        }

        private static void DrawPs3(DrawingGroup g)
        {
            Scene(g, "#262B37", "#07090E", "#9AA8C4", 116, 46, 180, 92);
            // Rounded glossy black body
            RRect(g, 50, 30, 132, 46, 12, Linear("#4A5264", "#080A0F"));
            RRect(g, 56, 33, 120, 32, 10, Linear("#2E3544", "#10141C"));
            RRect(g, 74, 38, 84, 8, 4, Solid(Colors.White, 24));
            // Silver curved trim
            Shape(g, "M 58 42 Q 116 28 174 42", null, Solid("#D9DEE8", 230), 2.2);
            Shape(g, "M 68 36 Q 116 27 164 36", null, Solid(Colors.White, 110), 1.2);
            // Front seam and small details
            RRect(g, 62, 62, 108, 2, 1, Solid("#030406", 220));
            Shape(g, "M 100 50 L 100 56 L 112 56", null, Solid("#9BA6BA", 160), 1.2);
            RRect(g, 136, 50, 16, 4, 2, Solid("#9BA6BA", 150));
            Oval(g, 164, 54, 3, 3, Solid("#6BE38C"));
        }

        private static void DrawPs2(DrawingGroup g)
        {
            Scene(g, "#0B1430", "#04060C", "#1F5BFF", 116, 56, 185, 96);
            // Raised top and main slab
            RRect(g, 56, 39, 120, 14, 5, Linear("#303642", "#12151B"));
            RRect(g, 48, 48, 136, 25, 6, Linear("#22262F", "#08090C"));
            RRect(g, 58, 42, 116, 3, 1.5, Solid(Colors.White, 30));
            // Blue center accent
            RRect(g, 106, 39, 20, 34, 5, Linear("#3D80FF", "#0F36A6"));
            RRect(g, 112, 43, 6, 26, 3, Solid("#8FB8FF", 160));
            // Disc tray seams
            RRect(g, 62, 56, 36, 2, 1, Solid("#020306", 200));
            RRect(g, 134, 56, 36, 2, 1, Solid("#020306", 200));
            // Front ports and LED
            RRect(g, 166, 63, 12, 4, 2, Solid("#0A0C11"));
            Oval(g, 172, 51, 3, 3, Solid("#4D9BFF"));
        }

        private static void DrawPs1(DrawingGroup g)
        {
            Scene(g, "#2B3242", "#0B0E15", "#C8CFDA", 116, 46, 180, 92);
            // Base and top shell
            RRect(g, 56, 54, 120, 18, 5, Linear("#8F8F86", "#4C4B45"));
            RRect(g, 60, 40, 112, 26, 6, Linear("#E9E7DF", "#A5A399"));
            RRect(g, 68, 44, 96, 4, 2, Solid(Colors.White, 90));
            // Disc lid and hub
            Oval(g, 80, 41, 38, 24, Linear("#F4F2EA", "#B9B7AD"), Solid("#6D6C65", 170), 1.2);
            Oval(g, 94, 48, 10, 10, Solid("#8B8A82"));
            Oval(g, 97, 51, 4, 4, Solid("#E2E0D8"));
            // Colored buttons
            Oval(g, 150, 49, 5, 5, Solid("#3DBE6B"));
            Oval(g, 158, 49, 5, 5, Solid("#E05B5B"));
            Oval(g, 154, 57, 5, 5, Solid("#3D7BE0"));
            // Seam and vents
            RRect(g, 64, 64, 104, 2, 1, Solid("#2A2A26", 170));
            Line(g, 70, 60, 70, 62, Solid("#3A3A35", 150), 1.2);
            Line(g, 74, 60, 74, 62, Solid("#3A3A35", 150), 1.2);
        }

        private static void DrawPsp(DrawingGroup g)
        {
            Scene(g, "#0A1A36", "#04070E", "#3E7CFF", 116, 48, 180, 92);
            RRect(g, 62, 21, 108, 54, 19, Linear("#343C4A", "#07090E"), Solid("#AEB7C8", 100), 1);
            // Screen bezel and display
            RRect(g, 83, 27, 66, 42, 5, Linear("#161D29", "#05070B"));
            RRect(g, 88, 31, 56, 34, 3, Linear("#2C539C", "#0A1430", 135));
            Shape(g, "M 90 36 L 138 31 L 144 37 L 90 44 Z", Solid(Colors.White, 26));
            // D-pad
            RRect(g, 68, 45, 12, 4, 2, Solid("#6A7384"));
            RRect(g, 72, 41, 4, 12, 2, Solid("#6A7384"));
            // Face buttons
            Oval(g, 154, 39, 5, 5, Solid("#D3D9E5"));
            Oval(g, 161, 46, 5, 5, Solid("#D3D9E5"));
            Oval(g, 154, 53, 5, 5, Solid("#D3D9E5"));
            Oval(g, 147, 46, 5, 5, Solid("#D3D9E5"));
            // Start / select
            RRect(g, 108, 68, 6, 2, 1, Solid("#AEB7C8", 180));
            RRect(g, 118, 68, 6, 2, 1, Solid("#AEB7C8", 180));
        }

        private static void DrawVita(DrawingGroup g)
        {
            Scene(g, "#0D1B38", "#04070F", "#4DA3FF", 116, 48, 180, 92);
            RRect(g, 60, 24, 112, 48, 20, Linear("#2B3342", "#080A0F"), Solid("#B9C2D2", 100), 1);
            RRect(g, 80, 28, 72, 40, 4, Linear("#18202D", "#05070B"));
            RRect(g, 85, 32, 62, 32, 2, Linear("#2D5AA8", "#09142E", 135));
            Shape(g, "M 87 37 L 140 32 L 145 38 L 87 45 Z", Solid(Colors.White, 26));
            // Sticks and face buttons
            Oval(g, 68, 38, 8, 8, Solid("#4B5464"));
            Oval(g, 68, 54, 8, 8, Solid("#4B5464"));
            Oval(g, 156, 38, 5, 5, Solid("#D3D9E5"));
            Oval(g, 163, 44, 5, 5, Solid("#D3D9E5"));
            Oval(g, 156, 50, 5, 5, Solid("#D3D9E5"));
            Oval(g, 149, 44, 5, 5, Solid("#D3D9E5"));
        }

        // ---------------------------------------------------------------- Xbox

        private static void DrawXbox(DrawingGroup g)
        {
            Scene(g, "#0B2A15", "#030604", "#39C861", 116, 48, 190, 98);
            RRect(g, 54, 32, 124, 46, 9, Linear("#2C3136", "#07090A"));
            RRect(g, 62, 36, 108, 12, 6, Solid(Colors.White, 20));
            // Green orb with dark rim
            Oval(g, 92, 34, 44, 44, Radial("#C4FFD2", "#1B8E44"), Solid("#0A3A1C"), 4);
            Oval(g, 103, 45, 22, 22, Linear("#34DD6E", "#0A4A22"));
            // Vents and seam
            Line(g, 146, 44, 146, 56, Solid("#66E48D", 190), 2);
            Line(g, 152, 44, 152, 56, Solid("#66E48D", 190), 2);
            Line(g, 158, 44, 158, 56, Solid("#66E48D", 190), 2);
            RRect(g, 62, 64, 108, 2, 1, Solid("#020403", 200));
            Oval(g, 168, 58, 4, 4, Solid("#39E66A"));
        }

        private static void DrawXbox360(DrawingGroup g)
        {
            Scene(g, "#0E2A1A", "#040806", "#5BFF8A", 132, 46, 175, 92);
            // Curved white body
            Shape(g, "M 46 52 Q 60 38 112 36 Q 158 34 184 45 L 180 63 Q 130 71 60 67 Z", Linear("#F7F9FB", "#A9B2BE"));
            Shape(g, "M 66 45 Q 112 38 158 41", null, Solid(Colors.White, 160), 1.6);
            // Power ring on the right
            Oval(g, 144, 43, 24, 24, Solid("#1B2027"), Solid("#DDE4EC", 190), 1.5);
            Oval(g, 148, 47, 16, 16, Solid("#0A0D10"), Solid("#4CE07A"), 2.4);
            Oval(g, 152, 51, 8, 8, Solid("#7DF2A0"));
            // Vents and LED
            Line(g, 70, 54, 70, 62, Solid("#7A8492", 170), 2);
            Line(g, 76, 54, 76, 62, Solid("#7A8492", 170), 2);
            Line(g, 82, 54, 82, 62, Solid("#7A8492", 170), 2);
            RRect(g, 100, 56, 30, 2, 1, Solid("#8B95A3", 160));
        }

        private static void DrawXboxOne(DrawingGroup g)
        {
            Scene(g, "#0D1A12", "#030504", "#5BD97E", 116, 54, 190, 98);
            // Glossy top slab
            RRect(g, 50, 29, 132, 22, 4, Linear("#3C444C", "#111418"));
            RRect(g, 58, 33, 116, 4, 2, Solid(Colors.White, 36));
            // Lower vented body
            RRect(g, 50, 51, 132, 26, 4, Linear("#22272D", "#080A0D"));
            for (int index = 0; index < 7; index++)
                Line(g, 132 + index * 6, 56, 132 + index * 6, 71, Solid("#3D444D", 200), 2);
            // Green light strip and power LED
            RRect(g, 54, 49, 124, 2.4, 1.2, Solid("#58E083", 80));
            RRect(g, 56, 49.5, 120, 1.4, 0.7, Solid("#7DF0A0"));
            Oval(g, 168, 58, 4, 4, Solid("#58E083"));
            RRect(g, 62, 58, 22, 2, 1, Solid("#0A0D10", 220));
        }

        private static void DrawSeriesX(DrawingGroup g)
        {
            Scene(g, "#0B2416", "#030604", "#4FE07D", 116, 42, 175, 98);
            // Tall tower
            RRect(g, 90, 5, 52, 82, 6, Linear("#30363E", "#050708"));
            RRect(g, 96, 11, 8, 68, 4, Solid(Colors.White, 22));
            // Green vent on the top
            Oval(g, 95, 9, 42, 19, Radial("#B6FFCC", "#1D9949"), Solid("#0A2B16"), 2.5);
            for (int index = 0; index < 6; index++)
                Line(g, 101 + index * 6, 11.5, 101 + index * 6, 25.5, Solid("#0A2B16", 200), 1.5);
            // Front seam, glow line and LED
            RRect(g, 96, 35, 40, 2, 1, Solid("#020303", 210));
            RRect(g, 115, 37, 2, 44, 1, Solid("#020303", 150));
            RRect(g, 139, 16, 2, 62, 1, Solid("#4FE07D", 130));
            Oval(g, 130, 74, 3, 3, Solid("#7DF0A0"));
        }

        private static void DrawSeriesS(DrawingGroup g)
        {
            Scene(g, "#102418", "#050806", "#C9D4E2", 116, 48, 180, 92);
            // White compact body
            RRect(g, 82, 24, 68, 52, 8, Linear("#FFFFFF", "#B7C2D1"));
            RRect(g, 90, 29, 52, 10, 5, Solid(Colors.White, 110));
            // Black vent circle
            Oval(g, 93, 33, 46, 32, Solid("#13161A"), Solid("#8E98A8", 150), 1.5);
            for (int index = 0; index < 5; index++)
                Line(g, 101 + index * 7, 39, 101 + index * 7, 59, Solid("#3E4650", 200), 2);
            // Seam and LED
            RRect(g, 90, 68, 52, 2, 1, Solid("#8E98A8", 130));
            Oval(g, 140, 64, 3.5, 3.5, Solid("#58E083"));
        }

        // ---------------------------------------------------------------- Nintendo

        private static void DrawSwitch(DrawingGroup g)
        {
            Scene(g, "#161B2C", "#070A12", "#7B3BFF", 116, 48, 190, 100);
            Oval(g, 36, 34, 76, 80, Radial(Hex("#FF3348"), 130, 0));
            Oval(g, 154, 34, 76, 80, Radial(Hex("#21A8FF"), 130, 0));
            // Left red Joy-Con
            RRect(g, 58, 17, 24, 62, 10, Linear("#FF4557", "#B41326"));
            RRect(g, 64, 33, 11, 11, 5.5, Solid("#1A1D25"));
            RRect(g, 69.5, 49, 4, 10, 2, Solid("#1A1D25"));
            // Right blue Joy-Con
            RRect(g, 150, 17, 24, 62, 10, Linear("#2BAEFF", "#0A5BC4"));
            Oval(g, 156, 56, 11, 11, Solid("#1A1D25"));
            Oval(g, 163, 32, 3.5, 3.5, Solid("#122033"));
            Oval(g, 160, 41, 3.5, 3.5, Solid("#122033"));
            Oval(g, 158, 49, 3.5, 3.5, Solid("#122033"));
            // Center tablet
            RRect(g, 80, 19, 72, 58, 5, Linear("#222A3B", "#090C13"));
            RRect(g, 86, 25, 60, 46, 3, Linear("#2F4368", "#0B1425", 135));
            Shape(g, "M 88 31 L 136 25 L 145 35 L 88 43 Z", Solid(Colors.White, 26));
            RRect(g, 92, 62, 48, 3, 1.5, Solid("#0A101B", 180));
            RRect(g, 110, 20, 12, 2, 1, Solid("#5E6B85"));
        }

        private static void DrawWii(DrawingGroup g)
        {
            Scene(g, "#14315E", "#070D1A", "#5FB8FF", 104, 46, 180, 94);
            // Stand
            Oval(g, 62, 72, 68, 12, Linear("#D6DEEA", "#7E8A9C"));
            // Vertical white console
            RRect(g, 70, 17, 48, 62, 8, Linear("#FFFFFF", "#BFCCDF"));
            RRect(g, 75, 22, 8, 52, 4, Solid(Colors.White, 120));
            // Disc slot and blue light
            RRect(g, 91, 27, 5, 31, 2.5, Solid("#0B1220"));
            RRect(g, 91.5, 28, 4, 27, 2, Solid("#48A9FF"));
            RRect(g, 89, 28, 9, 27, 4.5, Solid("#48A9FF", 55));
            Oval(g, 77, 64, 4, 4, Solid("#8C99AC"));
            // Wii remote
            RRect(g, 136, 20, 15, 54, 7.5, Linear("#FFFFFF", "#B7C3D7"));
            Oval(g, 140.5, 29, 6, 6, Solid("#2F6BFF"));
            RRect(g, 138, 42, 11, 3, 1.5, Solid("#A9B4C6"));
            Oval(g, 141, 51, 3.5, 3.5, Solid("#A9B4C6"));
            Oval(g, 141, 59, 3.5, 3.5, Solid("#A9B4C6"));
        }

        private static void DrawWiiU(DrawingGroup g)
        {
            Scene(g, "#122B52", "#060C18", "#5FB8FF", 128, 48, 180, 94);
            // White console in the back
            RRect(g, 48, 44, 52, 28, 6, Linear("#FFFFFF", "#C3CFE0"));
            RRect(g, 54, 50, 30, 4, 2, Solid("#8FA0B8"));
            // GamePad with screen
            RRect(g, 88, 26, 100, 58, 14, Linear("#F7F9FC", "#AEBACD"));
            RRect(g, 112, 32, 52, 30, 4, Linear("#2D4B86", "#0B1428", 135));
            Shape(g, "M 115 37 L 150 32 L 158 40 L 115 47 Z", Solid(Colors.White, 26));
            // Sticks and buttons
            Oval(g, 100, 34, 8, 8, Solid("#59637A"));
            Oval(g, 100, 56, 8, 8, Solid("#59637A"));
            Oval(g, 168, 34, 6, 6, Solid("#59637A"));
            Oval(g, 176, 44, 6, 6, Solid("#59637A"));
            Oval(g, 168, 54, 6, 6, Solid("#59637A"));
            Oval(g, 160, 44, 6, 6, Solid("#59637A"));
            RRect(g, 130, 70, 16, 4, 2, Solid("#7C879C"));
        }

        private static void DrawGameCube(DrawingGroup g)
        {
            Scene(g, "#2A1A55", "#0A0714", "#8C63F2", 116, 48, 185, 98);
            // Handle
            Shape(g, "M 96 30 Q 96 18 108 18 L 124 18 Q 136 18 136 30 L 130 35 L 102 35 Z", Linear("#8B6FE0", "#4B3596"));
            // Cube body
            RRect(g, 70, 30, 92, 48, 10, Linear("#7B5BD0", "#36216F"));
            RRect(g, 76, 34, 80, 18, 7, Solid(Colors.White, 24));
            // Disc lid
            Oval(g, 86, 38, 42, 32, Linear("#5C42A8", "#2D1B63"), Solid("#A48BF0", 150), 1.2);
            Oval(g, 102, 49, 10, 10, Solid("#261552"));
            // LED and vents
            Oval(g, 148, 60, 4, 4, Solid("#FFB454"));
            Line(g, 144, 43, 144, 55, Solid("#241450", 200), 2);
            Line(g, 150, 43, 150, 55, Solid("#241450", 200), 2);
        }

        private static void DrawSnes(DrawingGroup g)
        {
            Scene(g, "#2B2438", "#0B0912", "#B48CFF", 116, 48, 180, 94);
            // Raised cartridge ridge
            RRect(g, 82, 34, 68, 16, 6, Linear("#A3A8B4", "#6F7482"));
            RRect(g, 90, 38, 52, 5, 2.5, Solid("#3C404C"));
            // Console body
            RRect(g, 54, 44, 124, 30, 9, Linear("#E4E6EC", "#969BA8"));
            RRect(g, 58, 58, 116, 2, 1, Solid("#6C707C", 150));
            // Switches
            RRect(g, 72, 49, 18, 6, 3, Solid("#7D5FD1"));
            RRect(g, 94, 49, 18, 6, 3, Solid("#9D8BE0"));
            Oval(g, 148, 50, 6, 6, Solid("#7D5FD1"));
            Oval(g, 160, 50, 6, 6, Solid("#B9BFCC"));
            // Controller ports
            RRect(g, 66, 62, 12, 5, 2, Solid("#2A2D36"));
            RRect(g, 86, 62, 12, 5, 2, Solid("#2A2D36"));
        }

        private static void DrawNes(DrawingGroup g)
        {
            Scene(g, "#26272D", "#0A0A0D", "#FF5A5A", 124, 46, 180, 94);
            RRect(g, 56, 36, 120, 40, 6, Linear("#DEDEDA", "#8F8F8B"));
            RRect(g, 58, 40, 116, 8, 2, Solid("#1D1D22"));
            RRect(g, 58, 52, 116, 2, 1, Solid("#F3F3EF", 130));
            // Red buttons
            RRect(g, 144, 56, 10, 5, 2, Solid("#C93434"));
            RRect(g, 158, 56, 10, 5, 2, Solid("#C93434"));
            // Gray switches and front seam
            RRect(g, 68, 56, 14, 5, 2, Solid("#6C6C6A"));
            RRect(g, 86, 56, 14, 5, 2, Solid("#6C6C6A"));
            RRect(g, 60, 68, 112, 3, 1.5, Solid("#3B3B3A"));
            Oval(g, 164, 39, 3, 3, Solid("#D94848"));
        }

        private static void DrawN64(DrawingGroup g)
        {
            Scene(g, "#242830", "#080A0E", "#6FB7FF", 116, 46, 180, 92);
            // Cartridge slot
            RRect(g, 88, 26, 56, 14, 5, Linear("#565C6A", "#2D323C"));
            // Body
            RRect(g, 56, 34, 120, 44, 16, Linear("#404653", "#171A21"));
            RRect(g, 64, 38, 104, 12, 6, Solid(Colors.White, 22));
            // Controller ports
            Oval(g, 84, 58, 8, 8, Solid("#E6B84C"));
            Oval(g, 102, 58, 8, 8, Solid("#48C774"));
            Oval(g, 120, 58, 8, 8, Solid("#E05B5B"));
            Oval(g, 138, 58, 8, 8, Solid("#4C8FE6"));
            RRect(g, 82, 44, 16, 5, 2.5, Solid("#1B1E25"));
            Oval(g, 160, 52, 4, 4, Solid("#D95B5B"));
        }

        private static void DrawGameBoy(DrawingGroup g)
        {
            Scene(g, "#1A3226", "#060D09", "#9BBC0F", 116, 48, 180, 94);
            // Body
            RRect(g, 90, 8, 52, 80, 9, Linear("#EDEBE3", "#A8A69D"));
            RRect(g, 96, 12, 8, 62, 4, Solid(Colors.White, 85));
            // Screen
            RRect(g, 98, 17, 36, 28, 4, Linear("#5B5E66", "#2F3138"));
            RRect(g, 102, 21, 28, 20, 2, Linear("#B7D34A", "#6F8D22"));
            RRect(g, 104, 23, 9, 3, 1, Solid(Colors.White, 70));
            // D-pad
            RRect(g, 100, 53, 16, 3, 1.5, Solid("#3B3D44"));
            RRect(g, 106.5, 46.5, 3, 16, 1.5, Solid("#3B3D44"));
            // A / B buttons
            Oval(g, 124, 54, 6, 6, Solid("#B5343F"));
            Oval(g, 116, 59, 6, 6, Solid("#B5343F"));
            // Start / select and speaker
            RRect(g, 108, 68, 12, 2.5, 1.2, Solid("#6E7078"));
            Line(g, 111, 73, 119, 68, Solid("#8A8C94"), 1.5);
            Line(g, 128, 72, 132, 72, Solid("#6E7078"), 1.2);
            Line(g, 128, 76, 132, 76, Solid("#6E7078"), 1.2);
            Line(g, 128, 80, 132, 80, Solid("#6E7078"), 1.2);
        }

        private static void DrawGba(DrawingGroup g)
        {
            Scene(g, "#221B4A", "#08061A", "#8F7BFF", 116, 48, 180, 94);
            // Body
            RRect(g, 60, 28, 112, 42, 20, Linear("#6C58D8", "#2B216B"));
            RRect(g, 70, 32, 36, 8, 4, Solid(Colors.White, 30));
            // Screen
            RRect(g, 88, 34, 56, 30, 4, Linear("#252A36", "#0D1018"));
            RRect(g, 92, 37, 48, 24, 2, Linear("#B4CF52", "#5E7F20", 135));
            // D-pad and buttons
            RRect(g, 68, 47, 14, 3, 1.5, Solid("#2C2E36"));
            RRect(g, 73.5, 41.5, 3, 14, 1.5, Solid("#2C2E36"));
            Oval(g, 158, 42, 6, 6, Solid("#2C2E36"));
            Oval(g, 150, 52, 6, 6, Solid("#2C2E36"));
            Line(g, 144, 62, 150, 66, Solid("#C7C3E8", 180), 1.5);
            Line(g, 148, 62, 154, 66, Solid("#C7C3E8", 180), 1.5);
        }

        private static void DrawGbc(DrawingGroup g)
        {
            Scene(g, "#221C4A", "#080714", "#B06CFF", 116, 48, 180, 94);
            // Translucent body
            RRect(g, 90, 9, 52, 78, 10, Linear("#8B66DA", "#3A2470"));
            RRect(g, 96, 13, 8, 58, 4, Solid(Colors.White, 80));
            // Screen
            RRect(g, 98, 18, 36, 29, 4, Linear("#4B5060", "#22262F"));
            RRect(g, 102, 22, 28, 21, 2, Linear("#A8D455", "#5A7E20"));
            RRect(g, 104, 24, 9, 3, 1, Solid(Colors.White, 70));
            // Controls
            RRect(g, 100, 54, 16, 3, 1.5, Solid("#2E3038"));
            RRect(g, 106.5, 47.5, 3, 16, 1.5, Solid("#2E3038"));
            Oval(g, 124, 55, 6, 6, Solid("#2E3038"));
            Oval(g, 116, 60, 6, 6, Solid("#2E3038"));
            RRect(g, 108, 70, 12, 2.5, 1.2, Solid("#5C4A8F"));
            Oval(g, 133, 16, 3, 3, Solid("#FF6B81"));
        }

        private static void DrawDs(DrawingGroup g)
        {
            Scene(g, "#1D2A44", "#080D18", "#8FB6FF", 116, 48, 180, 94);
            // Top lid
            RRect(g, 70, 10, 92, 38, 7, Linear("#DCE2EC", "#8F99AD"));
            RRect(g, 80, 15, 72, 28, 3, Linear("#2D4B86", "#0D1830", 135));
            RRect(g, 82, 17, 22, 5, 2, Solid(Colors.White, 60));
            // Hinge
            RRect(g, 92, 45, 48, 6, 3, Linear("#AEB7C7", "#78849A"));
            // Bottom half
            RRect(g, 70, 48, 92, 34, 7, Linear("#D2D9E5", "#7F8A9F"));
            RRect(g, 84, 53, 44, 24, 3, Linear("#253B62", "#0C1628", 135));
            RRect(g, 86, 55, 16, 5, 2, Solid(Colors.White, 55));
            // D-pad and buttons
            RRect(g, 136, 60, 11, 2.5, 1.2, Solid("#555B68"));
            RRect(g, 140, 56, 2.5, 11, 1.2, Solid("#555B68"));
            Oval(g, 148, 62, 4, 4, Solid("#555B68"));
            Oval(g, 153, 68, 4, 4, Solid("#555B68"));
            Line(g, 144, 58, 148, 62, Solid("#8A93A3", 180), 1.5);
            Line(g, 148, 58, 152, 62, Solid("#8A93A3", 180), 1.5);
        }

        private static void Draw3ds(DrawingGroup g)
        {
            Scene(g, "#1B2D4F", "#070D1A", "#6FC3FF", 116, 48, 185, 94);
            // Wide top screen
            RRect(g, 58, 12, 116, 36, 7, Linear("#E4EAF2", "#8E9BB0"));
            RRect(g, 70, 17, 92, 26, 3, Linear("#2E5CA8", "#0B1832", 135));
            RRect(g, 72, 19, 26, 5, 2, Solid(Colors.White, 60));
            // Hinge
            RRect(g, 86, 46, 60, 6, 3, Linear("#B5BFCE", "#7C889C"));
            // Bottom half with pad and buttons
            RRect(g, 58, 49, 116, 34, 7, Linear("#D5DDE8", "#7E8B9F"));
            RRect(g, 84, 54, 48, 24, 3, Linear("#223A64", "#0B1528", 135));
            RRect(g, 75, 62, 14, 3, 1.5, Solid("#4B5363"));
            RRect(g, 80.5, 56.5, 3, 14, 1.5, Solid("#4B5363"));
            Oval(g, 146, 60, 5, 5, Solid("#4B5363"));
            Oval(g, 154, 68, 5, 5, Solid("#4B5363"));
            Oval(g, 138, 68, 5, 5, Solid("#4B5363"));
            Oval(g, 160, 58, 7, 7, Solid("#FF5A6E"));
        }

        // ---------------------------------------------------------------- Sega and others

        private static void DrawGenesis(DrawingGroup g)
        {
            Scene(g, "#0E1A33", "#04060C", "#FF4C4C", 124, 48, 180, 94);
            // Cartridge slot and body
            RRect(g, 70, 34, 62, 10, 4, Linear("#3A3D45", "#15171C"));
            RRect(g, 52, 42, 128, 30, 7, Linear("#2E3036", "#0A0B0D"));
            RRect(g, 56, 48, 120, 2, 1, Solid("#E04545"));
            // Disc lid and hub
            Oval(g, 136, 48, 28, 20, Linear("#3A3D45", "#15171C"), Solid("#555A65", 180), 1.5);
            Oval(g, 146, 54, 8, 6, Solid("#0B0C0E"));
            // Buttons and LED
            RRect(g, 62, 58, 12, 5, 2, Solid("#B9BDC7"));
            RRect(g, 78, 58, 8, 5, 2, Solid("#7A7F8A"));
            Oval(g, 168, 58, 4, 4, Solid("#E04545"));
        }

        private static void DrawDreamcast(DrawingGroup g)
        {
            Scene(g, "#2B2218", "#0C0A06", "#FF8A3D", 116, 48, 180, 94);
            // White curved body
            Shape(g, "M 46 62 Q 78 40 184 44 L 188 68 Q 126 78 54 74 Z", Linear("#FAFBFD", "#B7C0CD"));
            // Disc lid
            Oval(g, 102, 44, 58, 26, Linear("#FFFFFF", "#C9D1DD"), Solid("#8A94A4", 150), 1.2);
            Oval(g, 126, 52, 10, 10, Solid("#AAB3C2"));
            // Orange swirl
            Shape(g, "M 150 48 Q 172 46 175 56 Q 177 66 157 64", null, Solid("#FF7A2F"), 3);
            Shape(g, "M 156 52 Q 166 52 166 57", null, Solid("#FFB27A"), 1.5);
            // Seam and LED
            Shape(g, "M 54 68 Q 126 72 186 62", null, Solid("#7E8898", 160), 1.2);
            Oval(g, 168, 58, 4, 4, Solid("#FF8A3D"));
        }

        private static void DrawSaturn(DrawingGroup g)
        {
            Scene(g, "#151C2E", "#05070D", "#5B8FFF", 116, 48, 180, 94);
            RRect(g, 54, 36, 124, 40, 10, Linear("#3A3F4A", "#101216"));
            RRect(g, 60, 40, 112, 10, 5, Solid(Colors.White, 20));
            Oval(g, 80, 42, 46, 28, Linear("#4A505C", "#1A1D23"), Solid("#6C7382", 160), 1.2);
            Oval(g, 96, 50, 14, 10, Solid("#0A0B0E"));
            // Oval buttons
            RRect(g, 140, 52, 9, 5, 2.5, Solid("#9AA1AE"));
            RRect(g, 152, 52, 9, 5, 2.5, Solid("#9AA1AE"));
            RRect(g, 164, 52, 9, 5, 2.5, Solid("#9AA1AE"));
            RRect(g, 140, 62, 33, 3, 1.5, Solid("#5B8FFF", 190));
            Oval(g, 66, 60, 4, 4, Solid("#5B8FFF"));
        }

        private static void DrawGameGear(DrawingGroup g)
        {
            Scene(g, "#1A1830", "#07060E", "#5B8FFF", 116, 48, 180, 94);
            // Handheld body
            RRect(g, 58, 22, 116, 52, 18, Linear("#33343C", "#0B0C10"), Solid("#9AA1B0", 90), 1);
            // Screen
            RRect(g, 88, 28, 56, 36, 4, Linear("#1B2230", "#05070B"));
            RRect(g, 92, 32, 48, 28, 2, Linear("#2B5AA8", "#0B1630", 135));
            Shape(g, "M 94 37 L 132 32 L 138 38 L 94 44 Z", Solid(Colors.White, 26));
            // Controls
            RRect(g, 66, 45, 12, 4, 2, Solid("#8A91A0"));
            RRect(g, 70, 41, 4, 12, 2, Solid("#8A91A0"));
            Oval(g, 156, 42, 6, 6, Solid("#C3C9D6"));
            Oval(g, 163, 50, 6, 6, Solid("#C3C9D6"));
            // Red accents
            RRect(g, 62, 26, 10, 2.5, 1.2, Solid("#D93C3C"));
            RRect(g, 160, 26, 10, 2.5, 1.2, Solid("#D93C3C"));
        }

        private static void DrawNeoGeo(DrawingGroup g)
        {
            Scene(g, "#241414", "#0A0606", "#FFB03D", 116, 48, 180, 94);
            // Red cabinet body
            RRect(g, 54, 36, 124, 38, 6, Linear("#C93A3A", "#5A1414"));
            RRect(g, 58, 40, 116, 6, 3, Solid(Colors.White, 40));
            // Cartridge slots
            RRect(g, 64, 30, 52, 12, 3, Linear("#3A3D45", "#15171C"));
            RRect(g, 120, 30, 30, 12, 3, Linear("#3A3D45", "#15171C"));
            // Joystick ports and LED
            RRect(g, 66, 56, 16, 5, 2.5, Solid("#231014"));
            RRect(g, 90, 56, 16, 5, 2.5, Solid("#231014"));
            Oval(g, 162, 58, 4, 4, Solid("#FFC24F"));
            RRect(g, 64, 66, 104, 2, 1, Solid("#3A0E0E", 180));
        }

        private static void DrawAtari(DrawingGroup g)
        {
            Scene(g, "#2B1D12", "#0A0705", "#FFA34F", 116, 48, 180, 94);
            // Top ridge and black body
            RRect(g, 74, 32, 84, 12, 4, Linear("#2B2622", "#0E0C0B"));
            RRect(g, 54, 42, 124, 30, 7, Linear("#302A26", "#0C0A09"));
            // Wood-grain stripe
            RRect(g, 58, 54, 116, 10, 3, Linear("#7A4A24", "#3E2410"));
            for (int index = 0; index < 11; index++)
                Line(g, 66 + index * 10, 55.5, 66 + index * 10, 62.5, Solid("#2C1A0B", 140), 1.4);
            // Switches and cartridge slot
            RRect(g, 64, 45, 10, 5, 2, Solid("#B9B7AE"));
            RRect(g, 78, 45, 10, 5, 2, Solid("#B9B7AE"));
            RRect(g, 92, 45, 10, 5, 2, Solid("#B9B7AE"));
            RRect(g, 120, 44, 34, 6, 2, Solid("#050505"));
            Oval(g, 168, 56, 4, 4, Solid("#FFB454"));
        }

        private static void DrawArcade(DrawingGroup g)
        {
            Scene(g, "#2A1145", "#0A0614", "#FF4FD8", 116, 46, 180, 96);
            // Cabinet body
            Shape(g, "M 88 84 L 92 30 Q 116 20 140 30 L 144 84 Z", Linear("#3A2A66", "#120B24"));
            // Marquee
            RRect(g, 94, 14, 44, 12, 3, Linear("#FF5AD9", "#46C8FF", 0));
            RRect(g, 97, 17, 38, 6, 2, Solid(Colors.White, 60));
            // Screen
            RRect(g, 100, 32, 32, 26, 3, Linear("#1B3C7A", "#071024", 135));
            Shape(g, "M 102 36 L 126 32 L 130 38 L 102 43 Z", Solid(Colors.White, 40));
            // Control panel
            RRect(g, 90, 60, 52, 9, 4, Linear("#4A3A7A", "#1C1434"));
            Oval(g, 99, 62, 5, 5, Solid("#FF5AD9"));
            Oval(g, 109, 63, 4, 4, Solid("#46C8FF"));
            Oval(g, 117, 63, 4, 4, Solid("#FFD34F"));
            Line(g, 132, 60, 132, 68, Solid("#DCE4FF"), 2);
        }

        private static void DrawWindows(DrawingGroup g)
        {
            Scene(g, "#0B2752", "#050C19", "#4EA8FF", 116, 48, 185, 94);
            // Monitor
            RRect(g, 56, 17, 96, 55, 7, Linear("#232D3D", "#0B101A"));
            RRect(g, 62, 23, 84, 41, 3, Linear("#2B66D9", "#0B1E48", 135));
            // Four simple panes
            RRect(g, 91, 28, 11, 11, 1, Solid("#9BD2FF", 230));
            RRect(g, 106, 28, 11, 11, 1, Solid("#9BD2FF", 230));
            RRect(g, 91, 42, 11, 11, 1, Solid("#9BD2FF", 230));
            RRect(g, 106, 42, 11, 11, 1, Solid("#9BD2FF", 230));
            // Stand and tower
            RRect(g, 96, 72, 16, 8, 2, Solid("#76849B"));
            RRect(g, 80, 80, 48, 4, 2, Solid("#4C586E"));
            RRect(g, 162, 24, 18, 56, 4, Linear("#2E3849", "#0D1119"));
            Oval(g, 169, 32, 4, 4, Solid("#4EA8FF"));
            Line(g, 168, 42, 174, 42, Solid("#5B6880"), 1.5);
            Line(g, 168, 47, 174, 47, Solid("#5B6880"), 1.5);
        }

        private static void DrawGeneric(DrawingGroup g, string key)
        {
            string[] top = { "#1D2748", "#2B1B3E", "#12352F", "#3A2418", "#26313D" };
            string[] bottom = { "#080B14", "#0B0612", "#050D0B", "#0F0805", "#090D12" };
            string[] glow = { "#7B8CFF", "#C879FF", "#45E0B0", "#FFAE5C", "#6FC3FF" };
            int hash = 0;
            foreach (char letter in key) hash = (hash * 31 + letter) & 0x7fffffff;
            int index = hash % top.Length;
            Scene(g, top[index], bottom[index], glow[index], 116, 48, 180, 94);
            // Simple original console silhouette
            RRect(g, 62, 34, 108, 42, 10, Linear("#3A4356", "#10141C"));
            RRect(g, 70, 39, 92, 8, 4, Solid(Colors.White, 20));
            Oval(g, 92, 46, 38, 20, Linear("#4B5568", "#1B212C"), Solid(glow[index], 170), 1.5);
            RRect(g, 66, 62, 18, 5, 2, Solid("#C3CAD8"));
            RRect(g, 132, 58, 26, 2, 1, Solid("#C3CAD8", 160));
            Oval(g, 158, 58, 4, 4, Solid(glow[index]));
        }
    }
}
