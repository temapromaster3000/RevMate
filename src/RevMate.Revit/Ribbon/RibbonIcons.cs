using System;
using System.Windows;
using System.Windows.Media;

namespace RevMate.Revit.Ribbon
{
    /// <summary>
    /// Векторные иконки ленты в едином стиле: тёмный контур и аква-акцент.
    /// </summary>
    internal static class RibbonIcons
    {
        private static readonly Brush Dark = Freeze(new SolidColorBrush(Color.FromRgb(0x23, 0x30, 0x2F)));
        private static readonly Brush Aqua = Freeze(new SolidColorBrush(Color.FromRgb(0x85, 0xCE, 0xD1)));
        private static readonly Brush OnAqua = Freeze(new SolidColorBrush(Color.FromRgb(0x17, 0x34, 0x3B)));

        public static ImageSource Get(string key, int size)
        {
            switch ((key ?? string.Empty).ToLowerInvariant())
            {
                case "settings":
                    return Create(size, DrawSettings);
                case "sortaments":
                    return Create(size, DrawSortaments);
                case "schemes":
                    return Create(size, DrawSchemes);
                case "hello":
                    return Create(size, DrawHello);
                default:
                    return Create(size, DrawFallback);
            }
        }

        private static ImageSource Create(int size, Action<DrawingContext, int> draw)
        {
            DrawingGroup group = new DrawingGroup();
            using (DrawingContext context = group.Open())
            {
                double scale = size <= 16 ? 0.5 : 1.0;
                context.PushTransform(new ScaleTransform(scale, scale));
                draw(context, size);
                context.Pop();
            }

            group.Freeze();
            DrawingImage image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        private static void DrawSettings(DrawingContext context, int size)
        {
            Pen linePen = CreatePen(Dark, size <= 16 ? 3.0 : 2.0);
            Pen ringPen = CreatePen(Dark, size <= 16 ? 2.2 : 1.6);

            context.DrawLine(linePen, new Point(5, 9), new Point(27, 9));
            context.DrawLine(linePen, new Point(5, 16), new Point(27, 16));
            context.DrawLine(linePen, new Point(5, 23), new Point(27, 23));

            DrawKnob(context, 11, 9, size, ringPen);
            DrawKnob(context, 21, 16, size, ringPen);
            DrawKnob(context, 14, 23, size, ringPen);
        }

        private static void DrawKnob(DrawingContext context, double x, double y, int size, Pen ringPen)
        {
            double radius = size <= 16 ? 3.8 : 3.4;
            context.DrawEllipse(Aqua, ringPen, new Point(x, y), radius, radius);
        }

        private static void DrawSortaments(DrawingContext context, int size)
        {
            Pen ringPen = CreatePen(Aqua, size <= 16 ? 4.0 : 3.0);
            Pen innerPen = CreatePen(Dark, size <= 16 ? 2.0 : 1.5);
            Pen linePen = CreatePen(Dark, size <= 16 ? 2.8 : 2.0);

            Point center = new Point(10, 16);
            context.DrawEllipse(null, ringPen, center, 7, 7);
            context.DrawEllipse(null, innerPen, center, 3.2, 3.2);

            context.DrawLine(linePen, new Point(20, 10), new Point(28, 10));
            context.DrawLine(linePen, new Point(20, 16), new Point(28, 16));
            context.DrawLine(linePen, new Point(20, 22), new Point(28, 22));
        }

        private static void DrawSchemes(DrawingContext context, int size)
        {
            Pen linePen = CreatePen(Dark, size <= 16 ? 2.8 : 2.0);
            Pen aquaPen = CreatePen(Aqua, size <= 16 ? 4.2 : 3.2);
            Pen nodePen = CreatePen(Dark, size <= 16 ? 1.6 : 1.2);

            // Магистраль схемы
            context.DrawLine(aquaPen, new Point(6, 24), new Point(12, 24));
            context.DrawLine(aquaPen, new Point(12, 24), new Point(16, 11));
            context.DrawLine(aquaPen, new Point(16, 11), new Point(26, 11));

            // Ответвления
            context.DrawLine(linePen, new Point(16, 11), new Point(16, 20));
            context.DrawLine(linePen, new Point(16, 20), new Point(25, 20));
            context.DrawLine(linePen, new Point(16, 20), new Point(20, 27));

            // Узлы
            context.DrawEllipse(Aqua, nodePen, new Point(6, 24), 3.0, 3.0);
            context.DrawEllipse(Aqua, nodePen, new Point(26, 11), 3.0, 3.0);
            context.DrawEllipse(Aqua, nodePen, new Point(25, 20), 2.6, 2.6);
            context.DrawEllipse(Aqua, nodePen, new Point(20, 27), 2.6, 2.6);
        }

        private static void DrawHello(DrawingContext context, int size)
        {
            Pen ringPen = CreatePen(Aqua, size <= 16 ? 3.4 : 2.6);
            Pen wavePen = CreatePen(Dark, size <= 16 ? 2.8 : 2.0);

            context.DrawEllipse(null, ringPen, new Point(16, 16), 9.5, 9.5);

            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext geometryContext = geometry.Open())
            {
                geometryContext.BeginFigure(new Point(8, 18), false, false);
                geometryContext.BezierTo(
                    new Point(11, 12), new Point(14, 24), new Point(17, 18),
                    true, false);
                geometryContext.BezierTo(
                    new Point(20, 12), new Point(23, 24), new Point(25, 17),
                    true, false);
            }

            geometry.Freeze();
            context.DrawGeometry(null, wavePen, geometry);
        }

        private static void DrawFallback(DrawingContext context, int size)
        {
            Pen ringPen = CreatePen(Dark, size <= 16 ? 2.8 : 2.0);
            context.DrawEllipse(Aqua, ringPen, new Point(16, 16), 8, 8);
            context.DrawEllipse(OnAqua, null, new Point(16, 16), 2.5, 2.5);
        }

        private static Pen CreatePen(Brush brush, double thickness)
        {
            Pen pen = new Pen(brush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        private static Brush Freeze(Brush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}
