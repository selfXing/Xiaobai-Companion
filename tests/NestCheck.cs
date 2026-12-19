using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

// Real edit controls on a separate, noninteractive window desktop. No global
// keystrokes, default-desktop interaction, audio, Codex messages or user settings.
class NestCheck
{
  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, uint flags, uint access, IntPtr security);
  [DllImport("user32.dll", SetLastError = true)]
  static extern bool SetThreadDesktop(IntPtr h);
  [DllImport("user32.dll")]
  static extern bool CloseDesktop(IntPtr h);
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern IntPtr GetFocus();
  [DllImport("user32.dll")]
  static extern IntPtr GetActiveWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  static extern IntPtr SendMessage(IntPtr h, int code, IntPtr w, IntPtr l);
  static int n;
  static void OK(bool success, string label)
  {
    if (!success)
      throw new Exception(label + " (active=" + GetActiveWindow() + ",fg=" + GetForegroundWindow() + ",focus=" + GetFocus() + ")");
    n++;
    Console.WriteLine(label + " PASS");
  }

  static object Read(object o, string k)
  {
    return o.GetType().GetField(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(o);
  }

  static void Set(object o, string k, object value)
  {
    o.GetType().GetField(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).SetValue(o, value);
  }

  static object Call(object o, string k, params object[] args)
  {
    return o.GetType().GetMethod(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).Invoke(o, args);
  }

  static void Pump(int ms = 42)
  {
    var watch = Stopwatch.StartNew();
    do
    {
      Application.DoEvents();
      Thread.Sleep(6);
    }
    while (watch.ElapsedMilliseconds < ms);
  }

  [DllImport("user32.dll")]
  static extern IntPtr WindowFromPoint(Point p);
  [DllImport("user32.dll")]
  static extern int GetWindowLong(IntPtr h, int i);
  static void Mouse(Form f, int msg, Point p)
  {
    p = f.PointToClient(p);
    SendMessage(f.Handle, msg, (IntPtr)(msg == 0x201 ? 1 : msg == 0x204 ? 2 : 0), (IntPtr)((p.Y << 16) | (p.X & 65535)));
  }

  static Point Middle(Rectangle r)
  {
    return new Point(r.X + r.Width / 2, r.Y + r.Height * 2 / 3);
  }

  static void Press(PlayCard c, int i)
  {
    var list = (System.Collections.IList)Read(c, "buttons");
    var button = list[i];
    var p = Middle((Rectangle)Read(button, "box"));
    float k = (float)Read(c, "scale");
    var physical = c.PointToScreen(new Point((int)(p.X * k), (int)(p.Y * k)));
    Mouse(c, 0x201, physical);
    Pump(37);
    Mouse(c, 0x202, physical);
    Pump();
  }

  static void Shot(Form w, string name, string dir)
  {
    using (var b = new Bitmap(w.Width, w.Height))
    {
      w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height));
      b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }
  }

  static void Pictures(string dir)
  {
    using (var skin = new Skin())
    using (var art = new NestArt())
    using (var page = new Bitmap(1260, 744))
    using (var g = Graphics.FromImage(page))
    {
      g.Clear(Color.FromArgb(64, 57, 88));
      var actor = new Size(208, 225);
      for (int i = 0; i < 6; i++)
      {
        var box = new Rectangle(24 + 420 * (i % 3), 154 + 372 * (i / 3), 372, 188);
        using (var b = art.Render(box.Size, i == 0 ? 0 : i == 2 ? 7 : 15))
        {
          OK(b.GetPixel(0, 0).A == 0 && b.GetPixel(182, 139).A > 230 && b.GetPixel(0, b.Height - 1).A == 0, "transparent nest " + i);
          g.DrawImageUnscaled(b, box.Location);
        }

        if (i == 0)
          continue;
        var pos = NestArt.Guest(box, actor);
        int pose = new[]
        {
          0,
          49,
          182,
          183,
          130,
          135
        }[i];
        using (var original = skin.Render(pose, actor))
        using (var moving = pose >= 178 ? Skin.Animate(original, new ExpressionFrame { pose = pose, elapsed = 560 }) : null)
        using (var visible = NestArt.Tuck(moving ?? original, pos, box))
          g.DrawImageUnscaled(visible, pos.Location);
      }

      page.Save(Path.Combine(dir, "nest-check.png"), System.Drawing.Imaging.ImageFormat.Png);
    }
  }

  static void Logic(string root)
  {
    Directory.CreateDirectory(root);
    string f = Path.Combine(root, "old.ini");
    File.WriteAllLines(f, new[] { "xiaobai-magic-1", "82", "36", "8", "0", "1" });
    var book = new MagicBook(f);
    OK(book.mana == 82 && book.furniture == 0 && book.affection == 36 && book.gentle && !book.rhythm, "six-line save migrated");
    OK(book.Buy(0) && book.mana == 70 && book.Own(0) && !book.Buy(0) && book.mana == 70, "charge once");
    book = new MagicBook(f);
    OK(book.mana == 70 && book.furniture == 1 && book.energy == 8 && book.Buy(3) && book.mana == 34, "persist inventory and mana");
    book.mana = 3;
    OK(!book.Buy(2) && book.mana == 3 && !book.Own(2), "reject overdraft");
    var blocked = new MagicBook(Path.Combine(f, "unwritable.ini"));
    OK(!blocked.Buy(0) && !blocked.Own(0) && blocked.mana == 100, "failed purchase rolls back");
    Rectangle target;
    var area = new Rectangle(-1920, 0, 1920, 1060);
    OK(NestTrip.Seat(new Rectangle(-1710, 320, 1220, 700), area, new Size(192, 208), Point.Empty, out target) && area.Contains(target) && target.Bottom > 320, "window ledge with negative origin");
    OK(!NestTrip.Seat(new Rectangle(-1710, 110, 1220, 700), area, new Size(192, 208), Point.Empty, out target), "insufficient space");
    var t = new Companion.Target
    {
      bounds = new Rectangle(730, 350, 192, 208),
      solo = true,
      pid = -1,
      status = Mode.None
    };
    var bed = new Rectangle(974, 474, 344, 174);
    var trip = new NestTrip();
    trip.Start(t, VisitPlace.Nap, NestArt.Guest(bed, t.bounds.Size), 1, true);
    trip.Step(t, bed, 230);
    OK(trip.Flying && trip.point.X > t.bounds.X && trip.point.X < trip.rest.X, "flight interpolates");
    trip.Step(t, bed, 1900);
    OK(trip.InBed && trip.point == trip.rest, "in bed");
    bed.Offset(80, 30);
    trip.Step(t, bed, 2100);
    OK(trip.point == NestArt.Guest(bed, t.bounds.Size), "drag with sleeping guest");
    trip.Wake(t, 2200);
    int i = 0;
    foreach (int mark in new[]
    {
      0,
      2600,
      5230,
      7360
    }

    )
    {
      string title;
      var mood = new ExpressionFrame();
      trip.Step(t, bed, 2200 + mark);
      int pose = trip.Pose(2200 + mark, 1, out title, ref mood);
      var frames = new[]
      {
        183,
        44,
        128,
        132
      };
      OK(pose >= frames[i] && pose <= frames[i] + 3, "wake " + title);
      i++;
    }

    trip.Step(t, bed, 11000);
    trip.Step(t, bed, 13300);
    OK(!trip.Active && trip.point == t.bounds, "return without moving original");
    trip.Start(t, VisitPlace.Crystal, NestArt.Guest(bed, t.bounds.Size), 13500, true);
    trip.Step(t, bed, 15501);
    var state = new ExpressionFrame();
    string caption;
    OK(trip.Pose(16000, 1, out caption, ref state) == Performance.Orb && state.pose == Performance.Orb, "crystal ball");
    trip.Step(t, bed, 27900);
    OK(trip.step == VisitStep.Returning, "crystal timeout");
    trip.Start(t, VisitPlace.Ledge, target, 28000, false);
    t.bounds = new Rectangle(500, 500, 192, 208);
    trip.Step(t, bed, 29230);
    OK(!trip.Active, "stop stale geometry");
  }

  static void Exercise(string dir, string root)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Application.EnableVisualStyles();
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    Application.SetCompatibleTextRenderingDefault(false);
    string scratch = Path.Combine(dir, "Nest-" + Guid.NewGuid().ToString("N"));
    Pictures(dir);
    Logic(scratch);
    var area = Screen.PrimaryScreen.WorkingArea;
    var save = new Profile(scratch);
    save.Set("immersive", false);
    save.Set("habits", false);
    save.Set("accident", false);
    save.Flush(true);
    using (var other = new Form
    {
      ShowInTaskbar = false,
      StartPosition = FormStartPosition.Manual,
      Bounds = new Rectangle(10, 10, 225, 120)
    }

    )
    using (var g = new Gaze(scratch))
    {
      var outsider = new TextBox();
      other.Controls.Add(outsider);
      other.Show();
      other.Activate();
      outsider.Focus();
      Pump();
      var timer = (System.Windows.Forms.Timer)Read(g, "timer");
      timer.Stop();
      Activity.enabled = false;
      Companion.trackHost = false;
      var t = Companion.target = new Companion.Target
      {
        bounds = new Rectangle(area.Right - 254, area.Top + 246, 171, 185),
        status = Mode.None,
        dpi = 120,
        solo = true,
        pid = -1
      };
      var initial = t.bounds;
      var bed = (Gaze.MoonHome)Read(g, "bed");
      var trip = (NestTrip)Read(g, "trip");
      var card = (PlayCard)Read(g, "card");
      var book = card.life.magic;
      Action<long> draw = time =>
      {
        t.seen = Companion.time.ElapsedMilliseconds;
        Call(g, "DisplayGaze", t.bounds, new Point(0, 0), false, time);
      };
      draw(Companion.time.ElapsedMilliseconds);
      Pump();
      OK(g.Visible && bed.Visible && area.Contains(bed.scene) && !bed.scene.IntersectsWith(t.bounds), "standalone bed next to actor");
      OK((GetWindowLong(bed.Handle, -20) & 0x8080000) == 0x8080000 && outsider.Focused, "passive and layered");
      var r = bed.scene;
      var center = Middle(r);
      OK(WindowFromPoint(center) == bed.Handle && WindowFromPoint(r.Location) != bed.Handle, "alpha hit test");
      Mouse(bed, 0x201, center);
      var next = center;
      next.Offset(-94, 86);
      Mouse(bed, 0x200, next);
      Mouse(bed, 0x202, next);
      Pump(80);
      OK(bed.scene.X == r.X - 94 && bed.scene.Y == r.Y + 86 && new Profile(scratch).Num("bedX") == bed.scene.X && outsider.Focused, "drag bed saves and leaves focus");
      Mouse(bed, 0x204, next);
      Mouse(bed, 0x205, next);
      Pump();
      OK(card.Visible && ((string)Read(card, "headline")).Contains("月光小窝") && outsider.Focused, "right click on bed");
      Shot(card, "nest-panel", dir);
      Press(card, 3);
      OK(((string)Read(card, "headline")).Contains("装扮小店"), "open shop");
      Press(card, 0);
      OK(book.mana == 100 && (int)Read(card, "showArt") == 0, "free preview");
      Shot(card, "nest-shop", dir);
      Press(card, 1);
      OK(book.mana == 100 && !book.Own(0), "cancel purchase");
      Press(card, 0);
      Press(card, 0);
      OK(book.mana == 88 && book.Own(0) && new MagicBook(Path.Combine(scratch, "magic.ini")).Own(0), "confirm once");
      Press(card, 0);
      Press(card, 0);
      OK(book.mana == 88 && book.Own(0) && outsider.Focused, "redecorate without charge");
      Press(card, 5);
      OK(!card.Visible, "close");
      Mouse(bed, 0x201, next);
      Mouse(bed, 0x202, next);
      Pump();
      OK(trip.Active && trip.place == VisitPlace.Nap && trip.step == VisitStep.Flying, "click to sleep");
      draw(trip.trip.finish + 70);
      OK(trip.InBed && ((Rectangle)Read(g, "paintedBounds")) == trip.rest && t.bounds == initial, "land on bed");
      t.seen = Companion.time.ElapsedMilliseconds;
      Point body = Middle(trip.point);
      Mouse(g, 0x201, body);
      Mouse(g, 0x202, body);
      OK(trip.step == VisitStep.Waking, "click sleeping actor");
      draw(trip.since + 9000);
      draw(trip.trip.finish + 5);
      OK(!trip.Active && t.bounds == initial && outsider.Focused, "wake, return and focus");
      draw(Companion.time.ElapsedMilliseconds);
      t.seen = Companion.time.ElapsedMilliseconds;
      Point grab = Middle(initial);
      Mouse(g, 0x201, grab);
      Mouse(g, 0x200, next);
      Mouse(g, 0x202, next);
      OK(trip.Active && trip.place == VisitPlace.Nap, "drag pet onto bed");
      t.status = Mode.Ask;
      draw(Companion.time.ElapsedMilliseconds);
      OK(!trip.Active && t.bounds == initial, "Codex confirmation wins");
      t.status = Mode.None;
      Call(g, "HandleHome", 0);
      draw(Companion.time.ElapsedMilliseconds);
      OK(!bed.Visible && !new Profile(scratch).Yes("nest"), "stow persistently");
      Call(g, "HandleHome", 0);
      draw(Companion.time.ElapsedMilliseconds);
      OK(bed.Visible && bed.scene.X == r.X - 94, "reopen where placed");
      long future = Companion.time.ElapsedMilliseconds + 198000;
      Set(g, "lastAttention", 0L);
      draw(future);
      OK(trip.Active && trip.voluntary && trip.place == VisitPlace.Nap, "automatic nap when inactive");
      draw(trip.trip.finish + 80);
      OK(trip.InBed, "auto sleep lands");
      t.status = Mode.Think;
      draw(trip.trip.finish + 150);
      OK(!trip.Active && t.bounds == initial, "new work cancels automatic nap");
      Call(g, "Clear");
      OK(!bed.Visible && !g.Visible, "hide on pause");
      Companion.target = null;
    }
  }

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
          Exercise(args[0], args[1]);
          Console.WriteLine("ALL " + n);
          result = 0;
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
}
