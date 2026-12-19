using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

class IntegrationCheck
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

  static void WorkRules()
  {
    int full = Activity.major, any = Activity.finishes;
    var op = new Job();
    op.Apply("event_msg", "task_started", "", 500);
    op.Apply("event_msg", "task_complete", "", 5400);
    VerifyThat(Activity.major == full && Activity.finishes == any + 1, "short task counts without fireworks");
    op.Apply("event_msg", "task_started", "", 5500);
    op.Apply("event_msg", "task_complete", "", 95500);
    op.Apply("event_msg", "turn_complete", "", 95600);
    VerifyThat(Activity.major == full + 1 && Activity.finishes == any + 2, "long task counted once");
    op.Apply("event_msg", "task_started", "", 96000);
    op.Apply("event_msg", "turn_aborted", "", 196000);
    VerifyThat(Activity.major == full + 1, "abort silent");
    var area = new Rectangle(0, 0, 1400, 900);
    var pet = new Rectangle(302, 402, 192, 208);
    var away = Gaze.AwayFrom(pet, area, new Point(402, 609));
    VerifyThat(!away.Contains(new Point(402, 609)) && area.Contains(away) && away != pet, "safe offset");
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
    string dir = args[0], folder = Path.Combine(dir, "Combined-" + Guid.NewGuid().ToString("N"));
    try
    {
      WorkRules();
      var before = GetForegroundWindow();
      var area = Screen.PrimaryScreen.WorkingArea;
      var prefs = new Profile(folder);
      prefs.Set("x", area.Right - 300);
      prefs.Set("y", area.Bottom - 435);
      prefs.Set("accident", false);
      prefs.Flush(true);
      using (var g = new Gaze(folder))
      {
        ((System.Windows.Forms.Timer)Read(g, "timer")).Stop();
        var c = (PlayCard)Read(g, "card");
        var d = (Dragon)Read(g, "dragon");
        var fx = (MagicLayers)Read(g, "layers");
        var life = (Character)Read(g, "life");
        var skin = (Skin)Read(g, "skin");
        var t = Companion.target = g.Independent(Now);
        var p = Mid(t.bounds);
        c.Attach(t);
        Time(g, t, p, Now);
        var far = new Point(p.X - 480, p.Y - 29);
        Mouse(g, 0x204, p);
        Mouse(g, 0x205, p);
        VerifyThat(c.Visible, "menu on right click");
        c.stars = 146;
        c.Home();
        Photo(dir, "home", c);
        Hit(c, 9);
        Photo(dir, "daily-page", c);
        Hit(c, 1);
        VerifyThat(life.action == Habit.Comb && !c.Visible, "daily selection");
        Time(g, t, far, life.began + 1000);
        VerifyThat((int)Read(g, "rendered") == 134, "brush tail");
        life.Clear();
        c.Home();
        Hit(c, 10);
        Photo(dir, "growth-page", c);
        Hit(c, 0);
        Hit(c, 3);
        VerifyThat(skin.outfit == 3 && new Profile(folder).Num("outfit") == 3, "dress saved");
        Photo(dir, "outfit-page", c);
        Hit(c, 4);
        Hit(c, 1);
        VerifyThat(skin.ornament == 1, "ornament");
        Hit(c, 5);
        Hit(c, 2);
        Hit(c, 2);
        VerifyThat(d.fireColor == 2, "flame color");
        Hit(c, 5);
        Hit(c, 4);
        Hit(c, 0);
        Photo(dir, "stats-page", c);
        Hit(c, 3);
        Hit(c, 5);
        Hit(c, 5);
        Photo(dir, "tiers-page", c);
        c.Home();
        Hit(c, 8);
        Photo(dir, "more-page", c);
        Hit(c, 7);
        VerifyThat(!d.Casting && ((string)Read(c, "headline")).Contains("80"), "locked level");
        Hit(c, 0);
        Time(g, t, far, d.began + 1980);
        VerifyThat(d.Grown && d.book.mana == 100 && Actual(g).Height > t.bounds.Height && fx.behind.Visible, "preview at any rank");
        d.Reset();
        Time(g, t, far, Now);
        VerifyThat(Actual(g) == t.bounds && !fx.behind.Visible, "preview cleared");
        d.book.affection = 80;
        foreach (var s in new[]
        {
          Spell.Ink,
          Spell.Shower,
          Spell.Twins,
          Spell.Frost,
          Spell.Fizzle,
          Spell.Nova,
          Spell.Ascend
        }

        )
        {
          c.Home();
          Hit(c, 8);
          Hit(c, s == Spell.Ascend ? 7 : (int)s - (int)Spell.Ink == 7 ? 5 : (int)s - (int)Spell.Ink);
          Time(g, t, far, d.began + (s == Spell.Fizzle ? 675 : 1490));
          VerifyThat(d.spell == s && (!d.RearLayer || fx.behind.Visible) && (!d.FarLayer || fx.remote.Visible) && fx.front.Visible, "cast " + s);
          if (s == Spell.Twins)
            VerifyThat(d.minis != null, "two miniature skins");
          Time(g, t, far, d.end + 10);
          VerifyThat(!d.Casting && !fx.behind.Visible && !fx.remote.Visible && !fx.front.Visible, "clear " + s);
        }

        VerifyThat(d.book.mana == 0, "single charge for form");
        c.Home();
        Hit(c, 8);
        Hit(c, 7);
        VerifyThat(c.Visible && !d.Casting, "mana block");
        c.Reset();
        for (int i = 0; i < 3; i++)
        {
          Invoke(g, "StartSpell", Spell.Tail);
          d.Reset();
        }

        VerifyThat(life.action == Habit.Pout && life.feeling == Feeling.Sulking, "sulk after three");
        c.Launch(0);
        VerifyThat(life.tailCount == 0 && life.feeling == Feeling.Happy, "head soothes");
        c.Reset();
        d.Reset();
        long clock = Now;
        for (int i = 0; i < 12; i++)
          d.Beat(clock + i * 200, true);
        Invoke(g, "Attend", t, clock + 2270, far, false, false);
        VerifyThat(life.save.Num("best") == 12 && d.comboAt == clock + 2200, "combo stored");
        d.Reset();
        life.Clear();
        var flight = (Flight)Read(g, "flight");
        Rectangle start = t.bounds, up = start;
        up.Y = area.Top + 80;
        Set(g, "origin", start);
        Set(g, "carried", up);
        VerifyThat((bool)Invoke(g, "LetGo", t, area, Now) && flight.active, "high release");
        Invoke(g, "RunFlight", t, flight.finish);
        Time(g, t, far, flight.finish + 18);
        VerifyThat(t.bounds.Bottom == area.Bottom && g.Text.Contains("坐着晃腿"), "perched landing");
        Set(g, "edgeUntil", 0L);
        Invoke(g, "CommitMove", t, start, Now);
        Time(g, t, far, Now);
        var touch = new Point(start.Left - 7, p.Y);
        for (int i = 0; i < 4; i++)
          Invoke(g, "Attend", t, 52000L + i * 400, touch, true, true);
        Invoke(g, "Attend", t, 53610L, touch, false, false);
        VerifyThat(flight.active && flight.automatic && !flight.to.Contains(touch), "4 nearby clicks");
        flight.active = false;
        life.Clear();
        Time(g, t, p, Now);
        Mouse(g, 0x201, p);
        Mouse(g, 0x202, p);
        Mouse(g, 0x203, p);
        Mouse(g, 0x202, p);
        var w = (ChatWindow)Read(g, "chatWindow");
        VerifyThat(w != null && !w.IsDisposed && (long)Read(g, "jumpAt") < 0, "double click chat");
        var input = (TextBox)Read(w, "input");
        // A slow first chat launch may span a locator tick. Only a real host HWND can go stale.
        t.seen = Now - 2250;
        input.Text = "分身";
        Invoke(w, "Submit");
        VerifyThat(d.spell == Spell.Twins, "chat casts");
        Application.DoEvents();
        input.Text = "写到一半";
        input.Select(1, 2);
        for (int j = 0; j < 7; j++)
        {
          Time(g, t, far, d.began + 245 + j * 140);
          Application.DoEvents();
          if (!input.Focused || input.SelectionStart != 1 || input.SelectionLength != 2)
            throw new Exception("chat interrupted by effect");
        }

        VerifyThat(input.Text == "写到一半", "draft and focus retained during spell");
        d.Reset();
        Time(g, t, far, Now);
        Func<bool> kept = () => input.Focused && input.SelectionStart == 1 && input.SelectionLength == 2 && input.Text == "写到一半";
        Func<Form, bool> passive = surface => (GetWindowLong(surface.Handle, -20) & 0x08000088) == 0x08000088;
        var speech = (Speech)Read(g, "speech");
        var xButton = (Form)Read(speech, "close");
        long at = Now;
        for (int j = 0; j < 4; j++)
        {
          c.Home();
          Application.DoEvents();
          if (!c.Visible || !kept() || !passive(c))
            throw new Exception("panel activation " + j);
          c.Reset();
          Application.DoEvents();
          speech.Tell(t.bounds, t.dpi, Mode.Think, "我再想想", at, far);
          var bubble = (Rectangle)Read(speech, "paintedArea");
          speech.Tell(t.bounds, t.dpi, Mode.Think, "我再想想", at + 900, Mid(bubble));
          Application.DoEvents();
          if (!kept() || !speech.Visible || !xButton.Visible || !passive(speech) || !passive(xButton))
            throw new Exception("speech activation " + j);
          speech.HideLine();
          Application.DoEvents();
          Invoke(g, "HideActor");
          Time(g, t, far, at + 1010);
          Application.DoEvents();
          if (!kept() || !g.Visible || !passive(g))
            throw new Exception("actor activation " + j);
          d.Beat(at + 1060, true);
          Time(g, t, far, at + 1180);
          Application.DoEvents();
          if (!fx.front.Visible || !kept() || !passive(fx.front))
            throw new Exception("typing activation " + j);
          fx.HideAll();
          d.Reset();
          at += 1500;
        }

        VerifyThat(kept(), "typing, panel, speech, close button and actor retain focus");
        Invoke(g, "CloseTalk");
        VerifyThat(w.IsDisposed, "chat closes");
        Invoke(g, "Personalize");
        Application.DoEvents();
        var prefsWindow = (Form)Read(g, "personalWindow");
        var nameEditor = prefsWindow.ActiveControl as TextBox;
        VerifyThat(nameEditor != null && nameEditor.Focused, "name editor on open");
        nameEditor.Text = "测试用名字";
        nameEditor.SelectionStart = 2;
        for (int j = 0; j < 12; j++)
        {
          Time(g, t, far, Now + j * 80);
          Application.DoEvents();
        }

        VerifyThat(nameEditor.Focused && nameEditor.SelectionStart == 2 && nameEditor.Text == "测试用名字", "name editor caret retained");
        d.Beat(Now, true);
        Time(g, t, far, Now + 100);
        Application.DoEvents();
        VerifyThat(nameEditor.Focused && nameEditor.SelectionStart == 2 && fx.front.Visible, "name editor during typing effect");
        prefsWindow.Close();
        Application.DoEvents();
        VerifyThat(GetForegroundWindow() == before, "focus stayed put");
      }

      return 0;
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex);
      return 1;
    }
  }
}
