using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
class Win { public IntPtr H; public int Ws; public bool Float, Full; }
class Manager : IDisposable {
  readonly List<Win> wins = new List<Win>();
  bool scratch;
  public Action<string> Capture;
  public Action OpenCanvas; public Action<int> OpenSettings;
  readonly HashSet<uint> eaten = new HashSet<uint>();
  readonly Dictionary<string,string> binds = new Dictionary<string,string>();
  readonly Control ui = new Control();
  readonly Timer retile = new Timer { Interval = 150 }, drag = new Timer { Interval = 16 };
  readonly string hiddenFile = Path.Combine(Config.Dir, "hidden.txt");
  readonly N.Hook kbProc, mouseProc;
  readonly N.WinEvent evProc;
  IntPtr kbHook, mouseHook;
  int ws = 1, button; bool vertical; Point start, last; N.RECT from; IntPtr dragged;
  public Action OpenLauncher;

  public Manager() {
    var h = ui.Handle;
    Recover(); Reload();
    kbProc = Keyboard; mouseProc = Mouse; evProc = (a, ev, w, obj, c, t, tm) => { if (obj == 0 && w != IntPtr.Zero) Queue(); };
    var mod = N.GetModuleHandle(null);
    kbHook = N.SetWindowsHookEx(13, kbProc, mod, 0);
    mouseHook = N.SetWindowsHookEx(14, mouseProc, mod, 0);
    foreach (var r in new uint[][] { new uint[]{3,3}, new uint[]{0x16,0x17}, new uint[]{0x8001,0x8003}, new uint[]{0x8017,0x8018} })
      N.SetWinEventHook(r[0], r[1], IntPtr.Zero, evProc, 0, 0, 2);
    retile.Tick += (s, e) => { if (button != 0) return; retile.Stop(); Tile(); };
    drag.Tick += (s, e) => Drag();
    Queue();
  }
  public void Queue() { retile.Stop(); retile.Start(); }
  public void Reload() {
    binds.Clear();
    for (int i = 0; i < Config.Binds.GetLength(0); i++)
      binds[Normal(Config.Get("bind " + Config.Binds[i,0], Config.Binds[i,1]))] = Config.Binds[i,0];
    for (int n = 0; n <= 9; n++) { int w = n == 0 ? 10 : n; binds[Normal("Win+" + n)] = binds[Normal("Win+NumPad" + n)] = "ws " + w; binds[Normal("Win+Shift+" + n)] = "send " + w; }
  }
  static string Normal(string s) { var p = s.ToUpperInvariant().Replace(" ", "").Split('+'); Array.Sort(p); return string.Join("+", p); }
  static bool Down(int k) { return (N.GetAsyncKeyState(k) & 0x8000) != 0; }
  static bool WinDown() { return Down(0x5B) || Down(0x5C); }
  static void Mask() { N.keybd_event(0xE8, 0, 0, IntPtr.Zero); N.keybd_event(0xE8, 0, 2, IntPtr.Zero); } // stops Start/menu popping up

  IntPtr Keyboard(int code, IntPtr w, IntPtr l) {
    if (code >= 0) {
      var k = (N.KB)Marshal.PtrToStructure(l, typeof(N.KB));
      bool down = (int)w == 0x100 || (int)w == 0x104;
      if (!down && eaten.Remove(k.vk)) return (IntPtr)1;
      if (down && k.vk != 0xE8) {
        string name = k.vk >= 0x30 && k.vk <= 0x39 ? ((char)k.vk).ToString() : ((Keys)k.vk).ToString();
        string combo = (WinDown() ? "Win+" : "") + (Down(0x11) ? "Ctrl+" : "") + (Down(0x12) ? "Alt+" : "") + (Down(0x10) ? "Shift+" : "") + name;
        string action;
        bool modifier = (k.vk >= 0x10 && k.vk <= 0x12) || (k.vk >= 0x5B && k.vk <= 0x5C) || (k.vk >= 0xA0 && k.vk <= 0xA5);
        if (Capture != null && !modifier) { var got = Capture; Capture = null; eaten.Add(k.vk); Mask(); if (k.vk != 0x1B) ui.BeginInvoke((Action)(() => got(combo))); else ui.BeginInvoke((Action)(() => got(Config.Get("", "")))); return (IntPtr)1; }
        if (combo.Contains("+") && binds.TryGetValue(Normal(combo), out action)) {
          if (eaten.Add(k.vk)) { Mask(); ui.BeginInvoke((Action)(() => Run(action))); }
          return (IntPtr)1;
        }
      }
    }
    return N.CallNextHookEx(kbHook, code, w, l);
  }
  IntPtr Mouse(int code, IntPtr w, IntPtr l) {
    int m = (int)w;
    if (code >= 0 && m == 0x20A && WinDown()) {
      int delta = (short)(Marshal.ReadInt32(l, 8) >> 16); Mask();
      ui.BeginInvoke((Action)(() => Switch(Math.Max(1, Math.Min(10, ws + (delta < 0 ? 1 : -1))))));
      return (IntPtr)1;
    }
    if (code >= 0 && m != 0x200) {
      int b = m == 0x201 || m == 0x202 ? 1 : m == 0x204 || m == 0x205 ? 2 : m == 0x207 || m == 0x208 ? 3 : 0;
      bool down = m == 0x201 || m == 0x204 || m == 0x207;
      if (b != 0 && down && button == 0 && WinDown()) {
        button = b; start = last = Cursor.Position; Mask();
        dragged = N.GetAncestor(N.WindowFromPoint(start), 2);
        if (!Manageable(dragged)) dragged = IntPtr.Zero; else { N.GetWindowRect(dragged, out from); }
        drag.Start(); return (IntPtr)1;
      }
      if (!down && b != 0 && b == button) { ui.BeginInvoke((Action)Drop); return (IntPtr)1; }
    }
    return N.CallNextHookEx(mouseHook, code, w, l);
  }
  void Drag() {
    var p = Cursor.Position;
    if (p == last) return;
    if (dragged != IntPtr.Zero) {
      if (N.IsZoomed(dragged)) { N.ShowWindow(dragged, 9); N.GetWindowRect(dragged, out from); start = p; }
      int dx = p.X - start.X, dy = p.Y - start.Y, wd = from.R - from.L, ht = from.B - from.T;
      if (button == 1) N.SetWindowPos(dragged, IntPtr.Zero, from.L + dx, from.T + dy, 0, 0, 0x4015);
      else if (button == 2) N.SetWindowPos(dragged, IntPtr.Zero, 0, 0, Math.Max(200, wd + dx), Math.Max(150, ht + dy), 0x4016);
    }
    last = p;
  }
  void Drop() {
    drag.Stop(); Drag();
    var x = Find(dragged); int b = button; button = 0;
    if (x == null || x.Float) return;
    if (b == 1) {
      var target = Tiled().Find(o => o != x && Bounds(o.H).Contains(Cursor.Position));
      if (target != null) Swap(x, target);
    } else if (b == 2) {
      int width = Screen.FromHandle(x.H).WorkingArea.Width;
      Config.V["ratio"] = Math.Max(20, Math.Min(80, Config.Int("ratio", 50) + (last.X - start.X) * 100 / width)).ToString();
      Config.Save();
    }
    Queue();
  }

  static bool Manageable(IntPtr h) {
    if (!N.IsWindowVisible(h) || N.IsIconic(h) || N.GetWindow(h, 4) != IntPtr.Zero || N.GetWindowTextLength(h) == 0) return false;
    int style = N.GetWindowLong(h, -16), ex = N.GetWindowLong(h, -20), cloaked; uint pid;
    if ((ex & 0x80) != 0 || (style & 0x40000) == 0) return false;
    N.DwmGetWindowAttribute(h, 14, out cloaked, 4);
    N.GetWindowThreadProcessId(h, out pid);
    var c = new StringBuilder(256); N.GetClassName(h, c, 256);
    return cloaked == 0 && pid != Process.GetCurrentProcess().Id && c.ToString() != "Progman" && c.ToString() != "Shell_TrayWnd";
  }
  Win Find(IntPtr h) { return wins.Find(o => o.H == h); }
  void Sync() {
    wins.RemoveAll(o => !N.IsWindow(o.H) || (o.Ws == ws && !Manageable(o.H)));
    N.EnumWindows((h, l) => {
      if (Manageable(h)) { var o = Find(h); if (o == null) wins.Add(new Win { H = h, Ws = ws }); else if (o.Ws != -1) o.Ws = ws; }
      return true;
    }, IntPtr.Zero);
  }
  List<Win> Tiled() { return wins.FindAll(o => o.Ws == ws && !o.Float && !o.Full); }
  static Rectangle Bounds(IntPtr h) { N.RECT r; N.GetWindowRect(h, out r); return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); }
  static void Place(IntPtr h, Rectangle t) {
    if (N.IsZoomed(h)) N.ShowWindow(h, 9);
    N.RECT o, v; N.GetWindowRect(h, out o);
    if (N.DwmGetWindowAttribute(h, 9, out v, 16) == 0) // cancel invisible resize borders
      t = Rectangle.FromLTRB(t.Left - (v.L - o.L), t.Top - (v.T - o.T), t.Right + (o.R - v.R), t.Bottom + (o.B - v.B));
    N.SetWindowPos(h, IntPtr.Zero, t.X, t.Y, t.Width, t.Height, 0x4014);
  }
  public void Tile() {
    Sync();
    if (Config.Get("tiling", "1") != "1") return;
    int gap = Config.Int("gap", 8);
    foreach (var screen in Screen.AllScreens) {
      var list = Tiled().FindAll(o => Screen.FromHandle(o.H).DeviceName == screen.DeviceName);
      var area = Rectangle.Inflate(screen.WorkingArea, -gap, -gap);
      for (int i = 0; i < list.Count; i++) { // dwindle layout
        var cell = area;
        if (i < list.Count - 1) {
          double r = i == 0 ? Config.Int("ratio", 50) / 100.0 : 0.5;
          if ((area.Width >= area.Height) != vertical) {
            int cw = (int)((area.Width - gap) * r);
            cell.Width = cw; area = new Rectangle(area.X + cw + gap, area.Y, area.Width - cw - gap, area.Height);
          } else {
            int ch = (int)((area.Height - gap) * r);
            cell.Height = ch; area = new Rectangle(area.X, area.Y + ch + gap, area.Width, area.Height - ch - gap);
          }
        }
        Place(list[i].H, cell);
      }
    }
    foreach (var f in wins.FindAll(o => o.Ws == ws && o.Full)) Place(f.H, Screen.FromHandle(f.H).WorkingArea);
  }
  void Swap(Win a, Win b) { int i = wins.IndexOf(a), j = wins.IndexOf(b); wins[i] = b; wins[j] = a; }
  void Switch(int n) {
    if (n == ws) return;
    Sync();
    foreach (var o in wins) if (o.Ws == ws) N.ShowWindow(o.H, 0);
    ws = n; SaveHidden();
    foreach (var o in wins) if (o.Ws == ws) { N.ShowWindow(o.H, 8); N.SetForegroundWindow(o.H); }
    Queue();
  }
  // Remember hidden windows so a killed process never strands them.
  void SaveHidden() { File.WriteAllLines(hiddenFile, wins.FindAll(o => o.Ws != ws).ConvertAll(o => o.H.ToInt64().ToString()).ToArray()); }
  void Recover() {
    if (!File.Exists(hiddenFile)) return;
    foreach (var s in File.ReadAllLines(hiddenFile)) { long v; if (long.TryParse(s, out v) && N.IsWindow((IntPtr)v)) N.ShowWindow((IntPtr)v, 8); }
    File.Delete(hiddenFile);
  }
  public static void Start(string file) {
    try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
    catch (Exception e) { MessageBox.Show("Could not start " + file + ": " + e.Message, "WindowsTiled"); }
  }
  public List<IntPtr> Windows() { Sync(); return wins.FindAll(o => o.Ws == ws || (o.Ws == -1 && scratch)).ConvertAll(o => o.H); }
  public void Run(string a) {
    Sync();
    var cur = Find(N.GetForegroundWindow());
    if (a == "terminal") Start(Config.Get("terminal", "wt.exe"));
    else if (a == "files") Start("explorer.exe");
    else if (a == "browser") Start("https://duckduckgo.com");
    else if (a.StartsWith("launcher")) OpenLauncher();
    else if (a == "settings") OpenSettings(0);
    else if (a == "wallpapers") OpenSettings(1);
    else if (a == "next wallpaper") Wallpaper.Next();
    else if (a == "canvas") OpenCanvas();
    else if (a == "exit") Application.Exit();
    else if (a == "split") vertical = !vertical;
    else if (a == "gamemode") { bool on = Config.Get("tiling", "1") == "1"; Config.V["tiling"] = on ? "0" : "1"; VideoWall.Pause(on); }
    else if (a == "scratchpad") {
      scratch = !scratch;
      foreach (var o in wins.FindAll(w => w.Ws == -1)) { N.ShowWindow(o.H, scratch ? 8 : 0); if (scratch) N.SetForegroundWindow(o.H); }
      SaveHidden();
    }
    else if (a.StartsWith("ws ")) Switch(int.Parse(a.Substring(3)));
    else if (cur == null) return;
    else if (a == "send scratchpad") { cur.Ws = -1; cur.Float = true; scratch = false; N.ShowWindow(cur.H, 0); SaveHidden(); }
    else if (a.StartsWith("send ")) { int n = int.Parse(a.Substring(5)); if (n != ws) { cur.Ws = n; N.ShowWindow(cur.H, 0); SaveHidden(); } }
    else if (a == "close") N.PostMessage(cur.H, 0x10, IntPtr.Zero, IntPtr.Zero);
    else if (a == "kill") { uint pid; N.GetWindowThreadProcessId(cur.H, out pid); try { Process.GetProcessById((int)pid).Kill(); } catch (Exception e) { MessageBox.Show(e.Message, "WindowsTiled"); } }
    else if (a == "float") cur.Float = !cur.Float;
    else if (a == "fullscreen") cur.Full = !cur.Full;
    else {
      var parts = a.Split(' '); var c = Bounds(cur.H); Win best = null; int score = int.MaxValue;
      foreach (var o in wins.FindAll(w => w.Ws == ws && w != cur)) {
        var r = Bounds(o.H);
        int dx = r.X + r.Width / 2 - c.X - c.Width / 2, dy = r.Y + r.Height / 2 - c.Y - c.Height / 2;
        bool horizontal = parts[1] == "left" || parts[1] == "right";
        int along = horizontal ? dx : dy, across = horizontal ? dy : dx;
        if (parts[1] == "left" || parts[1] == "up") along = -along;
        int d = along + 2 * Math.Abs(across);
        if (along > 0 && d < score) { score = d; best = o; }
      }
      if (best == null) return;
      if (parts[0] == "swap") Swap(cur, best); else N.SetForegroundWindow(best.H);
    }
    Queue();
  }
  public void Dispose() {
    retile.Stop(); drag.Stop();
    N.UnhookWindowsHookEx(kbHook); N.UnhookWindowsHookEx(mouseHook);
    foreach (var o in wins) if (o.Ws != ws) N.ShowWindow(o.H, 8);
    if (File.Exists(hiddenFile)) File.Delete(hiddenFile);
  }
}
