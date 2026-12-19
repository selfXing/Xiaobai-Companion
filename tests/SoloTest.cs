using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

class SoloTest
{
  [DllImport("user32.dll")]
  static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
  [DllImport("user32.dll")]
  static extern IntPtr WindowFromPoint(Point p);
  static void Mouse(Form g, int msg, Point screen)
  {
    Point p = g.PointToClient(screen);
    int wp = msg == 0x201 ? 1 : msg == 0x204 ? 2 : 0;
    SendMessage(g.Handle, msg, (IntPtr)wp, (IntPtr)((p.Y << 16) | (p.X & 65535)));
  }

  static long Now
  {
    get
    {
      return Companion.time.ElapsedMilliseconds;
    }
  }

  static Companion.Target Await(Rectangle prior, IntPtr window)
  {
    Companion.Target q = null;
    for (int i = 0; i < 15; i++)
    {
      Thread.Sleep(54);
      q = Companion.Find();
      if (q != null && q.window == window && q.bounds != prior)
        break;
    }

    return q;
  }

  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern int GetWindowLong(IntPtr h, int idx);
  [DllImport("user32.dll")]
  static extern int GetWindowRgn(IntPtr h, IntPtr r);
  [DllImport("gdi32.dll")]
  static extern bool PtInRegion(IntPtr r, int x, int y);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
  [DllImport("gdi32.dll")]
  static extern bool DeleteObject(IntPtr r);
  [DllImport("user32.dll")]
  static extern bool GetWindowRect(IntPtr h, out Rectangle r);
  static void VerifyThat(bool success, string name)
  {
    if (!success)
      throw new Exception(name);
    Console.WriteLine(name + " passed");
  }

  static object Read(object o, string n)
  {
    return o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
  }

  static void Set(object o, string n, object v)
  {
    o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);
  }

  static bool IsExposed(IntPtr h, Point screen)
  {
    Rectangle bounds;
    GetWindowRect(h, out bounds);
    var shape = CreateRectRgn(0, 0, 1, 1);
    try
    {
      return GetWindowRgn(h, shape) == 0 || PtInRegion(shape, screen.X - bounds.X, screen.Y - bounds.Y);
    }
    finally
    {
      DeleteObject(shape);
    }
  }

  static Rectangle Actual(Form g)
  {
    Rectangle raw;
    GetWindowRect(g.Handle, out raw);
    return Rectangle.FromLTRB(raw.X, raw.Y, raw.Width, raw.Height);
  }

  static void CaptureSpeech(Rectangle r, string path)
  {
    Thread.Sleep(52);
    using (var b = new Bitmap(r.Width, r.Height))
    {
      using (var g = Graphics.FromImage(b))
        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
      b.Save(path);
    }
  }

  static Point Mid(Rectangle r)
  {
    return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
  }

  [DllImport("user32.dll")]
  static extern uint GetGuiResources(IntPtr h, uint what);
  static uint Gdi()
  {
    using (var p = System.Diagnostics.Process.GetCurrentProcess())
      return GetGuiResources(p.Handle, 0);
  }

  static object Invoke(object o, string n, params object[] args)
  {
    return o.GetType().GetMethod(n, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).Invoke(o, args);
  }

  static Point At(PlayCard card, int i)
  {
    var list = (System.Collections.IList)Read(card, "buttons");
    Rectangle r = (Rectangle)Read(list[i], "box");
    float s = (float)Read(card, "scale");
    var mid = Mid(r);
    return card.PointToScreen(new Point((int)(mid.X * s), (int)(mid.Y * s)));
  }

  static void Hit(PlayCard card, int i)
  {
    Point p = At(card, i);
    Mouse(card, 0x200, p);
    Mouse(card, 0x201, p);
    Mouse(card, 0x202, p);
  }

  static void Photo(string dir, string name, Form w)
  {
    using (var b = new Bitmap(w.Width, w.Height))
    {
      w.DrawToBitmap(b, w.ClientRectangle);
      b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }
  }

  static void Time(Gaze g, Companion.Target a, Point p, long ms)
  {
    a.seen = Now;
    Invoke(g, "DisplayGaze", a.bounds, p, false, ms);
  }

  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
  [DllImport("user32.dll", SetLastError = true)]
  static extern bool SetThreadDesktop(IntPtr h);
  [DllImport("user32.dll")]
  static extern bool CloseDesktop(IntPtr h);
  static int Main(string[] args)
  {
    if (args[0] == "--restore")
    {
      PetMask.Recovery();
      return 0;
    }

    var h = CreateDesktop("XiaobaiCheck" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, 0, 0x00c7, IntPtr.Zero);
    if (h == IntPtr.Zero)
    {
      Console.WriteLine("desktop creation " + Marshal.GetLastWin32Error());
      return 2;
    }

    int result = 1;
    try
    {
      Thread ui = new Thread(delegate ()
      {
        try
        {
          if (!SetThreadDesktop(h))
            throw new Exception("desktop isolation " + Marshal.GetLastWin32Error());
          result = Exercise(args);
        }
        catch (Exception err)
        {
          Console.WriteLine(err);
        }
      });
      ui.SetApartmentState(ApartmentState.MTA);
      ui.Start();
      ui.Join();
    }
    finally
    {
      CloseDesktop(h);
    }

    return result;
  }

  static int Exercise(string[] args)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string folder = Path.Combine(args[0], "solo-" + Guid.NewGuid().ToString("N"));
    try
    {
      var before = GetForegroundWindow();
      var visible = Companion.Find();
      var initial = Screen.PrimaryScreen.WorkingArea;
      var prefs = new Profile(folder);
      prefs.Set("x", initial.Right - 512);
      prefs.Set("y", initial.Bottom - 366);
      prefs.Flush(true);
      var original = Rectangle.Empty;
      using (var g = new Gaze(folder))
      {
        ((System.Windows.Forms.Timer)Read(g, "timer")).Stop();
        var c = (PlayCard)Read(g, "card");
        var d = (Dragon)Read(g, "dragon");
        VerifyThat(g.PickHost(null, 0) == null, "initial grace");
        var t = g.PickHost(null, 1250);
        Companion.target = t;
        VerifyThat(t != null && t.solo && t.window == IntPtr.Zero && g.PickHost(null, 125000).solo, "independent survives beyond 90s");
        t.seen = Now;
        c.Attach(t);
        var mid = Mid(t.bounds);
        var away = new Point(mid.X - 700, mid.Y);
        Time(g, t, away, Now);
        VerifyThat(g.Visible && Actual(g) == t.bounds, "standalone drawn");
        var delta = new Point(mid.X - 32, mid.Y - 21);
        var start = t.bounds;
        Mouse(g, 0x201, mid);
        Mouse(g, 0x200, delta);
        Time(g, t, delta, Now);
        Mouse(g, 0x202, delta);
        Time(g, t, delta, Now);
        VerifyThat(t.bounds.X == start.X - 32 && t.bounds.Y == start.Y - 21, "solo drag");
        Mouse(g, 0x204, delta);
        Mouse(g, 0x205, delta);
        VerifyThat(c.Visible, "right click solo");
        c.CloseCard();
        Invoke(g, "StartSpell", Spell.Warp);
        d.destination = new Point(start.X - 50, start.Y - 65);
        d.warpAt = Now;
        d.began = Now - 2190;
        Time(g, t, away, Now + 1);
        Time(g, t, away, Now + 1300);
        VerifyThat(t.bounds.X == start.X - 50 && Actual(g) == t.bounds, "local teleport");
        original = t.bounds;
        var persisted = new Profile(folder);
        VerifyThat(persisted.Num("x") == original.X && persisted.Num("y") == original.Y, "independent location persisted");
        if (visible != null)
        {
          original = visible.bounds;
          visible.seen = Now;
          VerifyThat(g.PickHost(visible, Now) == visible, "native recognized");
        }

        VerifyThat(GetForegroundWindow() == before, "no activation");
        var watch = (ToolStripMenuItem)Read(g, "watch");
        VerifyThat(watch.Checked && Activity.enabled, "watcher follows the initial profile");
        watch.Checked = false;
        VerifyThat(!Activity.enabled && !new Profile(folder).Yes("watchCodexEvents"), "watcher opt-out persisted");
      }

      using (var again = new Gaze(folder))
      {
        ((System.Windows.Forms.Timer)Read(again, "timer")).Stop();
        VerifyThat(!((ToolStripMenuItem)Read(again, "watch")).Checked && !Activity.enabled, "watcher stays off at restart");
      }

      var loaded = new Profile(folder);
      VerifyThat(loaded.Num("x") == original.X && loaded.Num("y") == original.Y, "location persisted");
      if (visible != null)
        VerifyThat(Companion.Find().bounds == visible.bounds, "native pet untouched");
      return 0;
    }
    catch (Exception e)
    {
      Console.WriteLine(e);
      return 1;
    }
  }
}
