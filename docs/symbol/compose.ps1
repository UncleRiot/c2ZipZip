# Builds the icon from the original c2flux artwork: same frame, colors and glow; cylinder used twice.
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging;
public static class Icon {
  // Cylinder outline measured in the original: axis 236, half width 185.5, rim ellipses at y 97 (radius 63) and 396 (radius 70).
  const int Left = 50, Axis = 236, Solid = 190, Top = 33, Bottom = 467;
  static double Arc(int x) { double d = (x - Axis) / 185.5; return 64 * Math.Sqrt(Math.Max(0, 1 - d * d)); }
  // Clean cylinder: left half of the original, the part under the magnifier continued along the arc, then mirrored.
  public static Bitmap Cylinder(Bitmap s) {
    var c = new Bitmap((Axis - Left) * 2, Bottom - Top, PixelFormat.Format32bppArgb);
    for (int x = Left; x < Axis; x++) for (int y = Top; y < Bottom; y++) {
      // continue the lines along the arc with sub-pixel sampling, otherwise they show steps
      int sx = Math.Min(x, Solid); // the back edge of the lid (above y 97) curves the other way than the front lines
      double bend = Math.Max(-1, Math.Min(1, (y - 97) / 63.0));
      double sy = Math.Max(0, y - bend * (x > Solid ? Arc(x) - Arc(Solid) : 0));
      int y0 = (int)Math.Floor(sy); double f = sy - y0;
      Color a = s.GetPixel(sx, y0), b = s.GetPixel(sx, y0 + 1);
      var p = Color.FromArgb(Mix(a.A, b.A, f), Mix(a.R, b.R, f), Mix(a.G, b.G, f), Mix(a.B, b.B, f));
      var q = Color.FromArgb(p.A, p.R, p.G, p.B);
      c.SetPixel(x - Left, y - Top, q); c.SetPixel(c.Width - 1 - (x - Left), y - Top, q);
    }
    // cut along the outline (not by color), so rim highlights stay opaque and the edge is smooth
    var mask = Silhouette(c.Width, c.Height);
    for (int x = 0; x < c.Width; x++) for (int y = 0; y < c.Height; y++) { var p = c.GetPixel(x, y); c.SetPixel(x, y, Color.FromArgb(mask.GetPixel(x, y).A * p.A / 255, p.R, p.G, p.B)); }
    return c;
  }
  static int Mix(int a, int b, double f) { return (int)Math.Round(a + (b - a) * f); }
  static Bitmap Silhouette(int width, int height) {
    var mask = new Bitmap(width, height, PixelFormat.Format32bppArgb);
    float w = width - 1f, top = 97 - Top, bottom = 396 - Top;
    using (var g = Graphics.FromImage(mask)) using (var path = new GraphicsPath()) {
      g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      path.AddArc(0.5f, top - 62.5f, w, 125f, 180, 180);
      path.AddArc(0.5f, bottom - 69.5f, w, 139f, 0, 180);
      path.CloseFigure(); g.FillPath(Brushes.White, path);
    }
    return mask;
  }
  // Empty tile: only the blue motif (plus rim) is removed and filled smoothly from the surrounding orange.
  public static Bitmap Tile(Bitmap s) {
    int W = s.Width, H = s.Height, grow = 13;
    // The magnifier handle crossed the lower right rim: take it from the mirrored lower left corner before filling.
    var original = s; s = new Bitmap(s);
    for (int x = 340; x < W; x++) for (int y = 340; y < H; y++) if (!Inner(x, y)) s.SetPixel(x, y, original.GetPixel(W - 1 - x, y));
    var hole = new bool[W, H]; var v = new double[W, H, 3];
    for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) { var p = s.GetPixel(x, y); v[x, y, 0] = p.R; v[x, y, 1] = p.G; v[x, y, 2] = p.B; }
    for (int x = 34; x < 474; x++) for (int y = 26; y < 482; y++) {
      var p = s.GetPixel(x, y);
      if (p.A < 250 || p.B <= p.R - 40 || !Inner(x, y)) continue;
      for (int i = -grow; i <= grow; i++) for (int j = -grow; j <= grow; j++)
        if (i * i + j * j <= grow * grow && x + i > 0 && x + i < W - 1 && y + j > 0 && y + j < H - 1) hole[x + i, y + j] = Inner(x + i, y + j);
    }
    for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) if (hole[x, y]) { v[x, y, 0] = 255; v[x, y, 1] = 135; v[x, y, 2] = 15; }
    for (int n = 0; n < 6000; n++) for (int x = 1; x < W - 1; x++) for (int y = 1; y < H - 1; y++) if (hole[x, y])
      for (int k = 0; k < 3; k++) v[x, y, k] += 1.9 * ((v[x - 1, y, k] + v[x + 1, y, k] + v[x, y - 1, k] + v[x, y + 1, k]) / 4 - v[x, y, k]);
    var t = new Bitmap(s);
    for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) if (hole[x, y])
      t.SetPixel(x, y, Color.FromArgb(s.GetPixel(x, y).A, Clamp(v[x, y, 0]), Clamp(v[x, y, 1]), Clamp(v[x, y, 2])));
    return t;
  }
  static bool Inner(int x, int y) {
    const int L = 36, T = 30, R = 472, B = 480;
    const int Radius = 72;
    int dx = Math.Max(0, Math.Max(L + Radius - x, x - (R - Radius))), dy = Math.Max(0, Math.Max(T + Radius - y, y - (B - Radius)));
    return x >= L && x <= R && y >= T && y <= B && dx * dx + dy * dy <= Radius * Radius;
  }
  static int Clamp(double d) { return Math.Max(0, Math.Min(255, (int)Math.Round(d))); }
  static void Glow(Graphics g, GraphicsPath path) {
    for (int w = 26; w >= 12; w -= 2) using (var pen = new Pen(Color.FromArgb(16, 10, 40, 160), w)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
    var r = path.GetBounds();
    using (var fill = new LinearGradientBrush(new PointF(r.Left, r.Top - 1), new PointF(r.Left, r.Bottom + 1), Color.FromArgb(255, 38, 128, 250), Color.FromArgb(255, 0, 58, 200))) g.FillPath(fill, path);
    foreach (var layer in new[] { new[] { 10, 110, 0, 110, 255 }, new[] { 6, 220, 40, 170, 255 }, new[] { 2, 255, 215, 240, 255 } })
      using (var pen = new Pen(Color.FromArgb(layer[1], layer[2], layer[3], layer[4]), layer[0])) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
  }
  public static Bitmap Build(Bitmap s) {
    var cylinder = Cylinder(s); var icon = Tile(s);
    using (var g = Graphics.FromImage(icon)) {
      g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      int w = 250, h = w * cylinder.Height / cylinder.Width;
      g.DrawImage(cylinder, new Rectangle(46, 48, w, h));
      // soft dark rim so the copy stands clear of the original
      using (var shadow = new ImageAttributes()) {
        var m = new ColorMatrix(new[] { new float[] {0,0,0,0,0}, new float[] {0,0,0,0,0}, new float[] {0,0,0,0,0}, new float[] {0,0,0,0.05f,0}, new float[] {0.82f,0.2f,0f,0,1} });
        shadow.SetColorMatrix(m);
        for (int dx = -9; dx <= 9; dx += 3) for (int dy = -9; dy <= 9; dy += 3)
          g.DrawImage(cylinder, new Rectangle(204 + dx, 462 - h + dy, w, h), 0, 0, cylinder.Width, cylinder.Height, GraphicsUnit.Pixel, shadow);
      }
      g.DrawImage(cylinder, new Rectangle(204, 462 - h, w, h));
      using (var arrow = new GraphicsPath()) {
        arrow.AddBezier(310, 62, 378, 52, 420, 84, 418, 118);
        arrow.AddLine(418, 118, 448, 118); arrow.AddLine(448, 118, 392, 172); arrow.AddLine(392, 172, 336, 118); arrow.AddLine(336, 118, 368, 118);
        arrow.AddBezier(368, 118, 366, 98, 346, 92, 310, 98);
        arrow.CloseFigure(); Glow(g, arrow);
      }
    }
    return icon;
  }
}
'@
$source = New-Object Drawing.Bitmap (Join-Path $PSScriptRoot 'vorlage-c2flux.png')
"source $($source.Width)x$($source.Height)"
$icon = [Icon]::Build($source)
$icon.Save((Join-Path $PSScriptRoot 'c2zipzip-symbol-D.png'), [Drawing.Imaging.ImageFormat]::Png)
# small sizes side by side for a legibility check
$sheet = New-Object Drawing.Bitmap 240, 72; $g = [Drawing.Graphics]::FromImage($sheet); $g.InterpolationMode = 'HighQualityBicubic'; $g.Clear([Drawing.Color]::FromArgb(43,47,54))
$x = 8; foreach ($n in 64,48,32,24,16) { $g.DrawImage($icon, $x, 4, $n, $n); $x += $n + 8 }
$sheet.Save((Join-Path $PSScriptRoot 'c2zipzip-symbol-D-klein.png'), [Drawing.Imaging.ImageFormat]::Png)

# ANCHOR APP_ICON: Resources\App.ico is generated here from the composed artwork.
$frames = foreach ($n in 16,20,24,32,40,48,64,128,256) {
  $b = New-Object Drawing.Bitmap $n,$n; $g = [Drawing.Graphics]::FromImage($b)
  $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.SmoothingMode = 'AntiAlias'
  $g.DrawImage($icon, (New-Object Drawing.Rectangle 0,0,$n,$n))
  $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose()
  [pscustomobject]@{ Size = $n; Data = $m.ToArray() }
}
$out = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) { $w.Write([byte]($f.Size % 256)); $w.Write([byte]($f.Size % 256)); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$f.Data.Length); $w.Write([uint32]$offset); $offset += $f.Data.Length }
foreach ($f in $frames) { $w.Write($f.Data) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\..\Resources\App.ico'), $out.ToArray())
# same artwork for the application menu button
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\..\Resources\AppIcon.png'), ($frames | Where-Object Size -eq 128).Data)
