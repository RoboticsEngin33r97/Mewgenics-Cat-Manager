using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
// An original cat head drawn for the app icon (not taken from the game): thick black outline, wide head, big eyes.
static class P {
  static Geometry G(string s) => Geometry.Parse(s);
  static Drawing Cat() {
    var ink = new SolidColorBrush(Color.FromRgb(0x14,0x12,0x12));
    var outline = new Pen(ink, 11) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    var fur = new LinearGradientBrush(Color.FromRgb(0xF0,0xEE,0xEA), Color.FromRgb(0xB4,0xB0,0xAA), new Point(0.3,0), new Point(0.7,1));
    var inner = new SolidColorBrush(Color.FromRgb(0xE9,0x9A,0xA8));
    var g = new DrawingGroup();
    // ears behind the head
    g.Children.Add(new GeometryDrawing(fur, outline, G("M 62,98 C 50,70 42,42 44,18 C 72,28 96,46 112,66 Z")));
    g.Children.Add(new GeometryDrawing(fur, outline, G("M 194,98 C 206,70 216,44 214,20 C 186,28 160,46 144,66 Z")));
    g.Children.Add(new GeometryDrawing(inner, null, G("M 66,82 C 60,64 56,48 57,34 C 74,42 88,52 98,64 Z")));
    g.Children.Add(new GeometryDrawing(inner, null, G("M 190,82 C 196,64 201,48 200,36 C 183,42 168,52 158,64 Z")));
    // head: wide and a little lopsided
    g.Children.Add(new GeometryDrawing(fur, outline, G("M 30,138 C 22,86 70,56 128,58 C 190,56 236,88 226,140 C 232,200 184,232 126,230 C 70,232 22,200 30,138 Z")));
    // eyes: big, slightly different sizes
    g.Children.Add(new GeometryDrawing(Brushes.White, new Pen(ink, 8), new EllipseGeometry(new Point(88,136), 33, 37)));
    g.Children.Add(new GeometryDrawing(Brushes.White, new Pen(ink, 8), new EllipseGeometry(new Point(168,134), 29, 33)));
    g.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point(96,144), 11, 13)));
    g.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point(160,142), 10, 12)));
    g.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(100,139), 3.5, 3.5)));
    g.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(164,137), 3, 3)));
    // nose and mouth
    g.Children.Add(new GeometryDrawing(inner, new Pen(ink, 5), G("M 119,180 L 137,180 L 128,190 Z")));
    var mouth = new Pen(ink, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
    g.Children.Add(new GeometryDrawing(null, mouth, G("M 106,196 Q 117,208 128,194 Q 139,208 150,196")));
    // a few whisker strokes
    var whisker = new Pen(ink, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    g.Children.Add(new GeometryDrawing(null, whisker, G("M 52,184 L 86,186 M 56,200 L 88,194 M 204,182 L 172,186 M 200,198 L 170,194")));
    return g;
  }
  static byte[] Png(Drawing d, int size) {
    var dv = new DrawingVisual();
    using (var dc = dv.RenderOpen()) { dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0)); dc.DrawDrawing(d); }
    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv);
    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using var ms = new MemoryStream(); enc.Save(ms); return ms.ToArray();
  }
  [STAThread] static void Main(string[] a) {
    var cat = Cat(); var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
    var pngs = sizes.Select(s => Png(cat, s)).ToList();
    using var fs = File.Create(a[0]); using var w = new BinaryWriter(fs);
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
    var offset = 6 + (16 * sizes.Length);
    for (int i = 0; i < sizes.Length; i++) { w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32); w.Write(pngs[i].Length); w.Write(offset); offset += pngs[i].Length; }
    foreach (var p in pngs) w.Write(p);
    File.WriteAllBytes(a[1], Png(cat, 256));
  } }
