using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
class Item { public string Text; public Func<string> Value; public Action Go, Alt; public Action<int> Step; public Image Icon; public Color? Swatch; }
class GlassMenu : Form {
  readonly Timer anim = new Timer { Interval = 15 };
  List<Item> items = new List<Item>();
  Func<int, string, List<Item>> source; string[] tabs; bool grid;
  string query = ""; int tab, sel, top; float hx, hy, appear;
  public GlassMenu() {
    FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; KeyPreview = true;
    StartPosition = FormStartPosition.Manual; Font = new Font("Segoe UI Variable Text", 11);
    Deactivate += (s, e) => Hide();
    anim.Tick += (s, e) => {
      var c = Cell(sel);
      appear += (1 - appear) * .25f; hx += (c.X - hx) * .3f; hy += (c.Y - hy) * .3f; Opacity = appear;
      if (appear > .995f && Math.Abs(c.Y - hy) < .5f && Math.Abs(c.X - hx) < .5f) { appear = 1; Opacity = 1; anim.Stop(); }
      Invalidate();
    };
  }
  public void Open(string[] names, int start, bool tiles, Func<int, string, List<Item>> src) {
    tabs = names; tab = start; grid = tiles; source = src; query = ""; sel = top = 0; appear = 0; Opacity = 0;
    var a = Screen.FromPoint(Cursor.Position).WorkingArea;
    Size = new Size(Math.Min(700, a.Width), Math.Min(540, a.Height));
    Location = new Point(a.X + (a.Width - Width) / 2, a.Y + (a.Height - Height) / 2);
    Reload(); Show(); Activate(); N.SetForegroundWindow(Handle);
    int round = 2; N.DwmSetWindowAttribute(Handle, 33, ref round, 4);
  }
  public void Reload() { items = source(tab, query); sel = Math.Max(0, Math.Min(sel, items.Count - 1)); Move(0); }
  bool Tiles { get { return grid || (tabs.Length > 1 && tab == 1); } }
  int Cols { get { return Tiles ? 3 : 1; } }
  int RowH { get { return Tiles ? 140 : 52; } }
  Rectangle Cell(int i) { int w = (Width - 40) / Cols; return new Rectangle(20 + i % Cols * w, 110 + (i / Cols - top) * RowH, w - 6, RowH - 6); }
  void Move(int by) {
    sel = Math.Max(0, Math.Min(items.Count - 1, sel + by));
    int visible = (Height - 120) / RowH, row = sel / Cols;
    if (row < top) top = row; if (row >= top + visible) top = row - visible + 1;
    anim.Start(); Invalidate();
  }
  void Do(Action a) { if (a != null) { a(); if (Visible) Reload(); } }
  Item Current { get { return items.Count > 0 ? items[sel] : null; } }
  void Tab(int t) { tab = t; sel = top = 0; query = ""; appear = .4f; Reload(); }
  protected override bool ProcessCmdKey(ref Message m, Keys k) {
    var it = Current;
    if (k == Keys.Escape) Hide();
    else if (k == Keys.Down) Move(Cols);
    else if (k == Keys.Up) Move(-Cols);
    else if (k == Keys.Left || k == Keys.Right) {
      int d = k == Keys.Left ? -1 : 1;
      if (Tiles) Move(d); else if (it != null && it.Step != null) Do(() => it.Step(d));
    }
    else if (k == Keys.Tab && tabs.Length > 1) Tab((tab + 1) % tabs.Length);
    else if (k == Keys.Enter) { if (it != null) Do(it.Go); else if (query.Length > 0) { Hide(); Manager.Start(query); } }
    else if (k == Keys.Delete) { if (it != null) Do(it.Alt); }
    else return base.ProcessCmdKey(ref m, k);
    return true;
  }
  protected override void OnKeyPress(KeyPressEventArgs e) {
    if (e.KeyChar == '\b') { if (query.Length > 0) query = query.Substring(0, query.Length - 1); }
    else if (!char.IsControl(e.KeyChar)) query += e.KeyChar; else return;
    sel = top = 0; Reload();
  }
  int Hit(Point p) { for (int i = 0; i < items.Count; i++) if (p.Y > 100 && Cell(i).Contains(p)) return i; return -1; }
  protected override void OnMouseMove(MouseEventArgs e) { int i = Hit(e.Location); if (i >= 0 && i != sel) { sel = i; anim.Start(); } }
  protected override void OnMouseClick(MouseEventArgs e) {
    if (tabs.Length > 1 && e.Y < 46) { int t = (e.X - 20) / 150; if (t >= 0 && t < tabs.Length) Tab(t); return; }
    int i = Hit(e.Location); if (i < 0) return;
    sel = i; var it = items[i];
    if (e.Button == MouseButtons.Right) Do(it.Alt);
    else if (it.Step != null) Do(() => it.Step(e.X < Width / 2 ? -1 : 1));
    else Do(it.Go);
  }
  protected override void OnMouseWheel(MouseEventArgs e) { Move(e.Delta > 0 ? -Cols : Cols); }
  public static GraphicsPath Round(RectangleF r, float d) {
    var p = new GraphicsPath();
    p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
  }
  static void Pill(Graphics g, RectangleF r, Color c, float d) { using (var p = Round(r, d)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
    var s = Screen.FromControl(this).Bounds; var accent = Wallpaper.Current;
    g.DrawImage(Wallpaper.Blurred(), new Rectangle(s.X - Left, s.Y - Top, s.Width, s.Height));
    using (var b = new SolidBrush(Color.FromArgb(120, accent.R / 4, accent.G / 4, accent.B / 4))) g.FillRectangle(b, ClientRectangle);
    for (int t = 0; t < tabs.Length; t++) TextRenderer.DrawText(g, tabs[t], Font, new Point(24 + t * 150, 18), t == tab ? Color.White : Color.Silver);
    Pill(g, new RectangleF(20, 52, Width - 40, 44), Color.FromArgb(70, 0, 0, 0), 44);
    TextRenderer.DrawText(g, query.Length > 0 ? query : "Type to search…", Font, new Point(40, 63), query.Length > 0 ? Color.White : Color.Silver);
    g.SetClip(new Rectangle(0, 104, Width, Height - 108));
    if (items.Count > 0) { var c = Cell(sel); Pill(g, new RectangleF(hx, hy, c.Width, c.Height), Color.FromArgb(150, accent), 20); }
    for (int i = 0; i < items.Count; i++) {
      var r = Cell(i); if (r.Bottom < 100 || r.Top > Height) continue;
      var it = items[i];
      if (i != sel) Pill(g, r, Color.FromArgb(28, 255, 255, 255), 20);
      int x = r.X + 14;
      if (it.Swatch != null) Pill(g, new RectangleF(x, r.Y + 8, Tiles ? r.Width - 28 : 30, Tiles ? 90 : 30), it.Swatch.Value, 14);
      else if (it.Icon != null) g.DrawImage(it.Icon, Tiles ? new Rectangle(r.X + 8, r.Y + 8, r.Width - 16, 96) : new Rectangle(x, r.Y + 7, 32, 32));
      var text = new Rectangle(Tiles ? x : x + 44, Tiles ? r.Bottom - 26 : r.Y, r.Width - (Tiles ? 20 : 70), Tiles ? 22 : r.Height);
      TextRenderer.DrawText(g, it.Text, Font, text, Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
      if (it.Value != null) TextRenderer.DrawText(g, it.Value(), Font, new Rectangle(r.X, r.Y, r.Width - 16, r.Height), Color.WhiteSmoke, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
    }
  }
}
static class Wallpaper {
  [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap); }
  [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IImageFactory f);
  [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
  static readonly Dictionary<string, Image> thumbs = new Dictionary<string, Image>();
  static Bitmap blurred; public static Color Current = Color.FromArgb(122, 162, 247);
  public static bool IsVideo(string p) { return p.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase); }
  public static Image Thumb(string path) {
    Image img; if (thumbs.TryGetValue(path, out img)) return img;
    try {
      var id = typeof(IImageFactory).GUID; IImageFactory f; IntPtr bmp;
      SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out f);
      if (f.GetImage(new Size(480, 270), 0, out bmp) == 0) { img = Image.FromHbitmap(bmp); DeleteObject(bmp); }
    } catch (Exception) { /* no thumbnail codec for this file */ }
    return thumbs[path] = img ?? new Bitmap(16, 9);
  }
  public static Color Accent(Image img) {
    using (var s = new Bitmap(img, 32, 32)) {
      double r = 0, g = 0, b = 0, total = 0;
      for (int x = 0; x < 32; x++) for (int y = 0; y < 32; y++) {
        var p = s.GetPixel(x, y); double w = .05 + p.GetSaturation() * (1 - Math.Abs(p.GetBrightness() - .5));
        r += p.R * w; g += p.G * w; b += p.B * w; total += w;
      }
      return Color.FromArgb((int)(r / total), (int)(g / total), (int)(b / total));
    }
  }
  public static Color For(string path) {
    var hex = Config.Get("color:" + path, "");
    return hex.Length == 6 ? ColorTranslator.FromHtml("#" + hex) : Accent(Thumb(path));
  }
  public static Image Picture() { var p = Config.Get("current", ""); return File.Exists(p) ? Thumb(p) : null; }
  public static Bitmap Blurred() {
    if (blurred != null) return blurred;
    var p = Picture();
    using (var small = p == null ? new Bitmap(48, 27) : new Bitmap(p, 48, 27)) {
      blurred = new Bitmap(960, 540);
      using (var g = Graphics.FromImage(blurred)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(small, new Rectangle(-20, -12, 1000, 564)); }
    }
    return blurred;
  }
  public static void Set(string path) {
    if (!File.Exists(path)) return;
    var c = For(path);
    Config.V["current"] = path; Config.Save(); Current = c; blurred = null;
    try {
      if (IsVideo(path)) VideoWall.Play(path); else { VideoWall.Stop(); N.SystemParametersInfo(20, 0, path, 3); }
    } catch (Exception e) { MessageBox.Show("Wallpaper failed: " + e.Message, "WindowsTiled"); }
    int abgr = unchecked((int)0xFF000000) | c.B << 16 | c.G << 8 | c.R;
    var palette = new byte[32]; double[] shade = { 1.6, 1.4, 1.2, 1, .85, .7, .55, 1 };
    for (int i = 0; i < 8; i++) {
      palette[i*4] = (byte)Math.Min(255, c.R * shade[i]); palette[i*4+1] = (byte)Math.Min(255, c.G * shade[i]); palette[i*4+2] = (byte)Math.Min(255, c.B * shade[i]);
    }
    const string root = @"Software\Microsoft\Windows\CurrentVersion\";
    Put(@"Control Panel\Desktop", "AutoColorization", 0);
    Put(@"Software\Microsoft\Windows\DWM", "AccentColor", abgr);
    Put(@"Software\Microsoft\Windows\DWM", "ColorizationColor", c.ToArgb());
    Put(root + @"Explorer\Accent", "AccentColorMenu", abgr);
    Put(root + @"Explorer\Accent", "StartColorMenu", abgr);
    Put(root + @"Explorer\Accent", "AccentPalette", palette);
    Put(root + @"Themes\Personalize", "ColorPrevalence", 1);
    IntPtr res; N.SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 200, out res);
  }
  static void Put(string key, string name, object value) { using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value); }
  public static List<string> Files() {
    var dir = Config.Get("folder", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
    var list = new List<string>();
    try {
      foreach (var f in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)) {
        var x = Path.GetExtension(f).ToLowerInvariant();
        if (x == ".jpg" || x == ".jpeg" || x == ".png" || x == ".bmp" || x == ".mp4") list.Add(f);
        if (list.Count == 60) break;
      }
    } catch (Exception) { /* folder missing or unreadable */ }
    return list;
  }
  public static void Next() { var f = Files(); if (f.Count > 0) Set(f[(f.IndexOf(Config.Get("current", "")) + 1) % f.Count]); }
}
static class Pages {
  public static readonly string[] Tabs = { "General", "Wallpapers", "Shortcuts" };
  static string colorFor, waiting;
  static bool Match(string s, string q) { return s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0; }
  public static void Launcher(GlassMenu menu) {
    var apps = new List<Item>(); var seen = new HashSet<string>();
    foreach (var root in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu }) {
      try {
        foreach (var f in Directory.GetFiles(Environment.GetFolderPath(root), "*.lnk", SearchOption.AllDirectories)) {
          var path = f; var name = Path.GetFileNameWithoutExtension(f);
          if (!seen.Add(name)) continue;
          Image icon = null; try { icon = Icon.ExtractAssociatedIcon(f).ToBitmap(); } catch (Exception) { }
          apps.Add(new Item { Text = name, Icon = icon, Go = () => { menu.Hide(); Config.V["use:" + name] = (Config.Int("use:" + name, 0) + 1).ToString(); Config.Save(); Manager.Start(path); } });
        }
      } catch (Exception) { /* unreadable start menu folder */ }
    }
    apps.Sort((a, b) => { int c = Config.Int("use:" + b.Text, 0) - Config.Int("use:" + a.Text, 0); return c != 0 ? c : string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase); });
    menu.Open(new[] { "Apps" }, 0, false, (t, q) => apps.FindAll(a => Match(a.Text, q)));
  }
  public static void Settings(GlassMenu menu, Manager manager, Action changed, int tab) {
    colorFor = waiting = null;
    menu.Open(Tabs, tab, false, (t, q) => (t == 0 ? General(manager, changed) : t == 1 ? (colorFor == null ? Walls(menu) : Colors(q)) : Keys_(menu, manager)).FindAll(i => (t == 1 && colorFor != null) || Match(i.Text, q)));
  }
  static Item Toggle(string text, string key, string def, Action after) {
    return new Item { Text = text, Value = () => Config.Get(key, def) == "1" ? "● On" : "○ Off", Go = () => { Config.V[key] = Config.Get(key, def) == "1" ? "0" : "1"; Config.Save(); after(); } };
  }
  static Item Number(string text, string key, int def, int min, int max, int by, Action after) {
    return new Item { Text = text, Value = () => "‹  " + Config.Int(key, def) + "  ›", Step = d => { Config.V[key] = Math.Max(min, Math.Min(max, Config.Int(key, def) + d * by)).ToString(); Config.Save(); after(); } };
  }
  static List<Item> General(Manager m, Action changed) {
    return new List<Item> {
      Toggle("Automatic tiling", "tiling", "1", m.Queue),
      Toggle("Start with Windows", "autostart", "0", () => Config.Autostart(Config.Get("autostart", "0") == "1", Application.ExecutablePath)),
      Number("Window gap", "gap", 8, 0, 60, 2, m.Queue), Number("First split %", "ratio", 50, 20, 80, 5, m.Queue),
      Number("Change wallpaper every (minutes)", "minutes", 0, 0, 240, 5, changed),
      new Item { Text = "Wallpaper folder", Value = () => Path.GetFileName(Config.Get("folder", "Pictures")), Go = () => { using (var d = new FolderBrowserDialog()) if (d.ShowDialog() == DialogResult.OK) { Config.V["folder"] = d.SelectedPath; Config.Save(); } } } };
  }
  static List<Item> Walls(GlassMenu menu) {
    return Wallpaper.Files().ConvertAll(f => new Item { Text = (Wallpaper.IsVideo(f) ? "▶ " : "") + Path.GetFileNameWithoutExtension(f) + "  (Del: color)", Icon = Wallpaper.Thumb(f), Go = () => Wallpaper.Set(f), Alt = () => colorFor = f });
  }
  static List<Item> Colors(string hex) {
    Action<string> pick = h => { if (h == null) Config.V.Remove("color:" + colorFor); else Config.V["color:" + colorFor] = h; Config.Save(); Wallpaper.Set(colorFor); colorFor = null; };
    var list = new List<Item> { new Item { Text = "Auto from wallpaper", Go = () => pick(null) } };
    int n; if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out n)) list.Add(new Item { Text = "Use #" + hex, Swatch = ColorTranslator.FromHtml("#" + hex), Go = () => pick(hex) });
    foreach (var h in "F7768E,FF9E64,E0AF68,9ECE6A,00A466,73DACA,0DB9D7,4FC3F7,7AA2F7,AD8EE6,B075C9,FF79C6,D60404,666666".Split(',')) { var v = h; list.Add(new Item { Text = "#" + v, Swatch = ColorTranslator.FromHtml("#" + v), Go = () => pick(v) }); }
    return list;
  }
  static List<Item> Keys_(GlassMenu menu, Manager m) {
    var list = new List<Item>();
    for (int i = 0; i < Config.Binds.GetLength(0); i++) {
      string a = Config.Binds[i,0], d = Config.Binds[i,1];
      list.Add(new Item { Text = a, Value = () => waiting == a ? "press new keys…" : Config.Get("bind " + a, d),
        Go = () => { waiting = a; m.Capture = combo => { if (combo.Length > 0) Config.V["bind " + a] = combo; Config.Save(); waiting = null; m.Reload(); menu.Reload(); }; } });
    }
    return list;
  }
}
