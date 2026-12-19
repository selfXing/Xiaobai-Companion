using System;
using System.Drawing;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;
using System.Collections.Generic;

// Cut only the desktop pet, activity list and hover bar out of the overlay.
// Never replace an existing window region. Only undo the exact mask created here.
internal sealed class PetMask : IDisposable
{
  [DllImport("user32.dll")]
  static extern bool GetWindowRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")]
  static extern int GetWindowRgn(IntPtr h, IntPtr rgn);
  [DllImport("user32.dll")]
  static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool draw);
  [DllImport("user32.dll")]
  static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")]
  static extern int GetWindowLong(IntPtr h, int index);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
  [DllImport("gdi32.dll")]
  static extern int CombineRgn(IntPtr dest, IntPtr outer, IntPtr inner, int mode);
  [DllImport("gdi32.dll")]
  static extern bool EqualRgn(IntPtr a, IntPtr b);
  [DllImport("gdi32.dll")]
  static extern bool DeleteObject(IntPtr o);
  [StructLayout(LayoutKind.Sequential)]
  struct Rect
  {
    public int left, top, right, bottom;
  }

  // A Chromium resize may remove the HWND region before the next frame.
  // Preserve the existing layered-window settings across that small gap.
  // Never opt a plain or per-pixel layered window into a new rendering mode.
  [DllImport("user32.dll")]
  static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
  [DllImport("user32.dll")]
  static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
  sealed class Layer
  {
    internal IntPtr h;
    internal int pid;
    internal uint color, flags;
    internal byte alpha;
    internal bool Owned()
    {
      int actual;
      return h != IntPtr.Zero && GetWindowThreadProcessId(h, out actual) != 0 && actual == pid && (GetWindowLong(h, -20) & 0x280088) == 0x280088;
    }

    internal static Layer Read(Companion.Target t)
    {
      var v = new Layer
      {
        h = t.window,
        pid = t.pid
      };
      if (!v.Owned() || !GetLayeredWindowAttributes(v.h, out v.color, out v.alpha, out v.flags) || v.flags > 3 || (v.flags & 2) != 0 && v.alpha == 0)
        return null;
      return v;
    }

    internal bool Obscure()
    {
      if (!Owned())
        return false;
      return SetLayeredWindowAttributes(h, color, 0, flags | 2u);
    }

    internal bool Restore()
    {
      uint key, f;
      byte a;
      if (!Owned() || !GetLayeredWindowAttributes(h, out key, out a, out f) || f != (flags | 2u) || a != 0 || key != color)
        return true;
      return SetLayeredWindowAttributes(h, color, alpha, flags);
    }

    internal string Encode()
    {
      return String.Join(" ", "L", h.ToInt64(), pid, color, alpha, flags);
    }

    internal static void Recover(string value)
    {
      if (String.IsNullOrEmpty(value))
        return;
      try
      {
        var a = value.Split(' ');
        if (a.Length != 6 || a[0] != "L")
          return;
        var v = new Layer
        {
          h = new IntPtr(long.Parse(a[1])),
          pid = int.Parse(a[2]),
          color = uint.Parse(a[3]),
          alpha = byte.Parse(a[4]),
          flags = uint.Parse(a[5])
        };
        if (!v.Owned() || v.flags > 3)
          return;
        using (var app = Process.GetProcessById(v.pid))
          if (app.ProcessName != "ChatGPT" && app.ProcessName != "Codex")
            return;
        v.Restore();
      }
      catch (Exception)
      {
      }
    }
  }

  Layer layer;
  void Undim()
  {
    if (layer == null || !layer.Restore())
      return;
    layer = null;
    try
    {
      if (backup != null && !backup.HasExited)
        backup.StandardInput.WriteLine("L");
    }
    catch (Exception)
    {
    }
  }

  void Dim(Companion.Target t)
  {
    if (layer != null && layer.h == t.window && layer.pid == t.pid)
      return;
    Undim();
    if (layer != null || t.inputFocused)
      return;
    var v = Layer.Read(t);
    if (v == null)
      return;
    try
    {
      backup.StandardInput.WriteLine(v.Encode());
    }
    catch (IOException)
    {
      return;
    }

    if (v.Obscure())
      layer = v;
  }

  IntPtr window, expected;
  int pid;
  string key;
  Companion.Target lastTarget;
  int lastMode = -1;
  long verifiedAt;
  void Verified(Companion.Target t, int mode, long now)
  {
    lastTarget = t;
    lastMode = mode;
    verifiedAt = now;
  }

  Process backup;
  readonly ManualResetEvent ready = new ManualResetEvent(false);
  static IntPtr Make(int w, int h, List<Rectangle> cuts)
  {
    if (w <= 0 || h <= 0 || w > 40000 || h > 40000 || cuts.Count < 1 || cuts.Count > 4)
      return IntPtr.Zero;
    // A full cut is a short, reversible transition mask for the dedicated
    // companion window only. Encode it with the same recovery format.
    if (cuts.Count == 1 && cuts[0] == new Rectangle(0, 0, w, h))
      return CreateRectRgn(0, 0, 0, 0);
    var region = CreateRectRgn(0, 0, w, h);
    if (region == IntPtr.Zero)
      return IntPtr.Zero;
    foreach (Rectangle box in cuts)
    {
      if (box.Width <= 0 || box.Height <= 0 || box.Left < 0 || box.Top < 0 || box.Right > w || box.Bottom > h)
      {
        DeleteObject(region);
        return IntPtr.Zero;
      }

      var cut = CreateRectRgn(box.Left, box.Top, box.Right, box.Bottom);
      int result = CombineRgn(region, region, cut, 4);
      DeleteObject(cut);
      if (result < 2)
      {
        DeleteObject(region);
        return IntPtr.Zero;
      }
    }

    return region;
  }

  static bool IsOurs(IntPtr win, int owner, IntPtr shape)
  {
    int p;
    if (win == IntPtr.Zero || shape == IntPtr.Zero || GetWindowThreadProcessId(win, out p) == 0 || p != owner)
      return false;
    var region = CreateRectRgn(0, 0, 0, 0);
    try
    {
      return GetWindowRgn(win, region) > 0 && EqualRgn(region, shape);
    }
    finally
    {
      DeleteObject(region);
    }
  }

  static void Restore(IntPtr win, int owner, IntPtr shape)
  {
    if (IsOurs(win, owner, shape))
      SetWindowRgn(win, IntPtr.Zero, true);
  }

  // The pipe closes even when Windows terminates the UI process unexpectedly.
  public static void Recovery()
  {
    string last = null, prev = null, layerState = null;
    try
    {
      Console.WriteLine("ready");
      Console.Out.Flush();
      string line;
      while ((line = Console.ReadLine()) != null)
      {
        if (line == "L")
          layerState = null;
        else if (line.StartsWith("L "))
          layerState = line;
        else
        {
          prev = last;
          last = line;
        }
      }
    }
    catch (IOException)
    {
    }

    Recover(last);
    Recover(prev);
    Layer.Recover(layerState);
  }

  static void Recover(string last)
  {
    if (String.IsNullOrEmpty(last))
      return;
    try
    {
      var a = last.Split(' ');
      if (a.Length < 8 || a.Length > 20 || a.Length % 4 != 0)
        return;
      var h = new IntPtr(long.Parse(a[0], CultureInfo.InvariantCulture));
      int owner = int.Parse(a[1]), p;
      if (GetWindowThreadProcessId(h, out p) == 0 || p != owner || (GetWindowLong(h, -20) & 0x88) != 0x88)
        return;
      using (var app = Process.GetProcessById(owner))
        if (app.ProcessName != "ChatGPT" && app.ProcessName != "Codex")
          return;
      var cuts = new List<Rectangle>();
      for (int i = 4; i < a.Length; i += 4)
        cuts.Add(new Rectangle(int.Parse(a[i]), int.Parse(a[i + 1]), int.Parse(a[i + 2]), int.Parse(a[i + 3])));
      var shape = Make(int.Parse(a[2]), int.Parse(a[3]), cuts);
      if (shape != IntPtr.Zero)
      {
        Restore(h, owner, shape);
        DeleteObject(shape);
      }
    }
    catch (Exception)
    {
    }
  }

  public PetMask()
  {
    try
    {
      var p = new ProcessStartInfo(typeof(PetMask).Assembly.Location, "--restore")
      {
        UseShellExecute = false,
        CreateNoWindow = true,
        WindowStyle = ProcessWindowStyle.Hidden,
        RedirectStandardInput = true,
        RedirectStandardOutput = true
      };
      backup = Process.Start(p);
      backup.StandardInput.AutoFlush = true;
      backup.OutputDataReceived += delegate (object sender, DataReceivedEventArgs e)
      {
        if (e.Data == "ready")
          try
          {
            ready.Set();
          }
          catch (ObjectDisposedException)
          {
          }
      };
      backup.BeginOutputReadLine();
    }
    catch (Exception)
    {
      backup = null;
    }
  }

  public bool Apply(Companion.Target target, bool replacePet, bool hideBar, bool hideList, bool relocating = false)
  {
    bool ok = ApplyRegion(target, replacePet, hideBar, hideList, relocating);
    if (ok && relocating)
      Dim(target);
    else if (!relocating)
      Undim();
    return ok;
  }

  bool ApplyRegion(Companion.Target target, bool replacePet, bool hideBar, bool hideList, bool relocating)
  {
    if (target == null || backup == null || backup.HasExited || !ready.WaitOne(0))
      return false;
    long now = Companion.time.ElapsedMilliseconds;
    int mode = relocating ? 8 : (replacePet ? 1 : 0) | (hideBar ? 2 : 0) | (hideList ? 4 : 0);
    if (!relocating && target == lastTarget && mode == lastMode && expected != IntPtr.Zero && now - verifiedAt < 180)
      return true;
    var h = target.window;
    Rect wr;
    int owner;
    if (!GetWindowRect(h, out wr) || GetWindowThreadProcessId(h, out owner) == 0 || owner != target.pid || !Companion.Visible(h))
      return false;
    int w = wr.right - wr.left, height = wr.bottom - wr.top;
    var r = target.bounds;
    var full = new Rectangle(wr.left, wr.top, w, height);
    var cuts = new List<Rectangle>(3);
    if (relocating)
    {
      // Move and resize may be committed in separate compositor frames.
      // Cover both the old and new positions (including a list that flips
      // between top and bottom) before forwarding any part of the drag.
      cuts.Add(full);
    }
    else if (replacePet)
    {
      // UI Automation rounds logical edges differently from the Win32 HWND.
      if (!Rectangle.Inflate(full, 2, 2).Contains(r))
        return false;
      cuts.Add(Rectangle.Intersect(r, full));
    }

    int pad = (int)Math.Ceiling(target.dpi / 96.0 * 21);
    if (!relocating && hideBar && !target.editing)
    {
      var bar = target.controls;
      if (bar.IsEmpty)
      {
        // Keep the hover hit area disabled even during the native entrance animation.
        int cx = r.Left + r.Width / 2, dx = (int)(target.dpi / 96.0 * 118);
        bar = new Rectangle(cx - dx, r.Bottom, 2 * dx, (int)(target.dpi / 96.0 * 48));
      }

      bar.Inflate(pad, pad);
      int y = Math.Max(r.Bottom - Math.Max(1, r.Height / 60), bar.Top);
      bar = Rectangle.FromLTRB(bar.Left, y, bar.Right, bar.Bottom);
      bar.Intersect(full);
      if (bar.Width > 0 && bar.Height > 0)
        cuts.Add(bar);
    }

    if (!relocating && hideList && !target.pills.IsEmpty)
    {
      var a = target.pills;
      a.Inflate(pad, pad);
      if (target.pills.Bottom <= r.Top + 2)
        a = Rectangle.FromLTRB(a.Left, a.Top, a.Right, Math.Min(r.Top + 3, a.Bottom));
      if (target.pills.Top >= r.Bottom - 2)
        a = Rectangle.FromLTRB(a.Left, Math.Max(r.Bottom - 2, a.Top), a.Right, a.Bottom);
      a.Intersect(full);
      if (a.Width > 0 && a.Height > 0 && !a.Contains(new Point(r.Left + r.Width / 2, r.Top + r.Height / 2)))
        cuts.Add(a);
    }

    if (cuts.Count == 0)
    {
      Clear();
      return true;
    }

    string k = String.Join(" ", h.ToInt64(), owner, w, height);
    for (int i = 0; i < cuts.Count; i++)
    {
      var box = cuts[i];
      box.Offset(-wr.left, -wr.top);
      cuts[i] = box;
      k += " " + String.Join(" ", box.Left, box.Top, box.Width, box.Height);
    }

    bool swap = h == window && owner == pid && IsOurs(window, pid, expected);
    if (swap && k == key)
    {
      Verified(target, mode, now);
      return true;
    }

    if (!swap)
    {
      ClearRegion();
      IntPtr check = CreateRectRgn(0, 0, 0, 0);
      int kind = GetWindowRgn(h, check);
      DeleteObject(check);
      if (kind != 0)
        return false;
    }

    var copy = Make(w, height, cuts);
    if (copy == IntPtr.Zero)
      return false;
    try
    {
      backup.StandardInput.WriteLine(k);
    }
    catch (Exception)
    {
      DeleteObject(copy);
      return false;
    }

    var mask = Make(w, height, cuts);
    if (mask == IntPtr.Zero || SetWindowRgn(h, mask, true) == 0)
    {
      if (mask != IntPtr.Zero)
        DeleteObject(mask);
      DeleteObject(copy);
      return false;
    }

    if (expected != IntPtr.Zero)
      DeleteObject(expected);
    window = h;
    pid = owner;
    expected = copy;
    key = k;
    Verified(target, mode, now);
    return true;
  }

  public void Clear()
  {
    ClearRegion();
    Undim();
  }

  void ClearRegion()
  {
    lastTarget = null;
    lastMode = -1;
    if (expected == IntPtr.Zero)
      return;
    Restore(window, pid, expected);
    DeleteObject(expected);
    expected = IntPtr.Zero;
    window = IntPtr.Zero;
    key = null;
  }

  public void Dispose()
  {
    Clear();
    if (backup != null)
    {
      try
      {
        backup.StandardInput.Close();
        backup.WaitForExit(900);
      }
      catch (Exception)
      {
      }

      backup.Dispose();
      backup = null;
    }

    ready.Dispose();
  }
}
