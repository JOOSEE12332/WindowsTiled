using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;
class CanvasView : Form {
  class Card { public IntPtr H, Thumb; public RectangleF World; public string Title; }
  readonly List<Card> cards = new List<Card>();
  readonly Dictionary<IntPtr, RectangleF> memory = new Dictionary<IntPtr, RectangleF>();
  readonly Timer anim = new Timer { Interval = 15 };
  float x, y, z = 1, tx, ty, tz = 1; bool closing; IntPtr chosen; Card held; Point last, pressed;
  public CanvasView() {
    FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; KeyPreview = true;
    StartPosition = FormStartPosition.Manual; Font = new Font("Segoe UI", 10);
    anim.Tick += (s, e) => Step();
    Deactivate += (s, e) => { if (Visible && !closing) Leave(IntPtr.Zero); };
  }
  public void Toggle(List<IntPtr> windows) {
    if (Visible) { Leave(IntPtr.Zero); return; }
    var screen = Screen.FromPoint(Cursor.Position).Bounds; Bounds = screen;
    x = y = tx = ty = 0; z = tz = 1; closing = false; chosen = IntPtr.Zero; held = null;
    Show(); Activate(); N.SetForegroundWindow(Handle);
    foreach (var h in windows) {
      IntPtr thumb; if (N.DwmRegisterThumbnail(Handle, h, out thumb) != 0) continue;
      N.RECT r; N.GetWindowRect(h, out r); RectangleF w;
      if (!memory.TryGetValue(h, out w)) w = new RectangleF(r.L - screen.X, r.T - screen.Y, r.R - r.L, r.B - r.T);
      var title = new StringBuilder(128); N.GetWindowText(h, title, 128);
      cards.Add(new Card { H = h, Thumb = thumb, World = w, Title = title.ToString() });
    }
    Fit(); anim.Start();
  }
  void Fit() {
    if (cards.Count == 0) { tz = 1; tx = ty = 0; return; }
    var all = cards[0].World; foreach (var c in cards) all = RectangleF.Union(all, c.World);
    tz = Math.Min(.75f, Math.Min(Width / (all.Width + 200), Height / (all.Height + 200)));
    tx = all.X + all.Width / 2 - Width / 2 / tz; ty = all.Y + all.Height / 2 - Height / 2 / tz;
  }
  RectangleF View(Card c) { return new RectangleF((c.World.X - x) * z, (c.World.Y - y) * z, c.World.Width * z, c.World.Height * z); }
  void Step() {
    x += (tx - x) * .2f; y += (ty - y) * .2f; z += (tz - z) * .2f;
    bool done = Math.Abs(tx - x) < 1 && Math.Abs(ty - y) < 1 && Math.Abs(tz - z) < .003f;
    if (done) { x = tx; y = ty; z = tz; anim.Stop(); }
    foreach (var c in cards) {
      var v = View(c);
      var p = new N.THUMB { flags = 1 | 4 | 8, opacity = 240, visible = 1, dest = new N.RECT { L = (int)v.X, T = (int)v.Y, R = (int)v.Right, B = (int)v.Bottom } };
      N.DwmUpdateThumbnailProperties(c.Thumb, ref p);
    }
    Invalidate();
    if (done && closing) {
      foreach (var c in cards) { memory[c.H] = c.World; N.DwmUnregisterThumbnail(c.Thumb); }
      cards.Clear(); Hide();
      if (chosen != IntPtr.Zero) N.SetForegroundWindow(chosen);
    }
  }
  void Leave(IntPtr target) {
    closing = true; chosen = target; tz = 1; tx = ty = 0;
    var c = cards.Find(o => o.H == target);
    if (c != null) { tx = c.World.X + c.World.Width / 2 - Width / 2; ty = c.World.Y + c.World.Height / 2 - Height / 2; }
    anim.Start();
  }
  Card At(Point p) { return cards.FindLast(c => View(c).Contains(p)); }
  protected override void OnMouseDown(MouseEventArgs e) { last = pressed = e.Location; held = e.Button == MouseButtons.Left ? At(e.Location) : null; }
  protected override void OnMouseMove(MouseEventArgs e) {
    if (e.Button == MouseButtons.None || closing) return;
    float dx = (e.X - last.X) / z, dy = (e.Y - last.Y) / z; last = e.Location;
    if (held != null) held.World.Offset(dx, dy); else { x = tx -= dx; y = ty -= dy; }
    anim.Start();
  }
  protected override void OnMouseUp(MouseEventArgs e) {
    if (held != null && Math.Abs(e.X - pressed.X) + Math.Abs(e.Y - pressed.Y) < 6) Leave(held.H);
    held = null;
  }
  protected override void OnMouseWheel(MouseEventArgs e) {
    float next = Math.Max(.08f, Math.Min(1f, tz * (e.Delta > 0 ? 1.2f : 1 / 1.2f)));
    tx += e.X / tz - e.X / next; ty += e.Y / tz - e.Y / next; tz = next; anim.Start();
  }
  protected override bool ProcessCmdKey(ref Message m, Keys k) {
    if (k == Keys.Escape) Leave(IntPtr.Zero);
    else if (k == Keys.Space || k == Keys.Home) Fit();
    else if (k == Keys.Left) tx -= 200; else if (k == Keys.Right) tx += 200;
    else if (k == Keys.Up) ty -= 200; else if (k == Keys.Down) ty += 200;
    else return base.ProcessCmdKey(ref m, k);
    anim.Start(); return true;
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; var pic = Wallpaper.Picture();
    if (pic != null) g.DrawImage(pic, ClientRectangle); else g.Clear(Color.FromArgb(24, 24, 37));
    g.SmoothingMode = SmoothingMode.AntiAlias;
    foreach (var c in cards) {
      var v = View(c); var frame = RectangleF.FromLTRB(v.X - 10, v.Y - 32, v.Right + 10, v.Bottom + 10);
      using (var p = GlassMenu.Round(frame, 24))
      using (var fill = new SolidBrush(Color.FromArgb(110, 30, 32, 48)))
      using (var edge = new Pen(Color.FromArgb(150, Wallpaper.Current), 2)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
      TextRenderer.DrawText(g, c.Title, Font, new Rectangle((int)v.X, (int)v.Y - 28, (int)v.Width, 22), Color.White, TextFormatFlags.EndEllipsis);
    }
  }
}
