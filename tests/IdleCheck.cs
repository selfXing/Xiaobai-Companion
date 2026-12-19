using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class IdleCheck
{
  static int n;
  static void OK(bool success, string name)
  {
    if (!success)
      throw new Exception(name);
    n++;
    Console.WriteLine(name + " PASS");
  }

  static object Read(object o, string k)
  {
    return o.GetType().GetField(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(o);
  }

  static object Call(object o, string k, params object[] args)
  {
    return o.GetType().GetMethod(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).Invoke(o, args);
  }

  static void Blink(int tempo)
  {
    var idle = new IdleMotion(new Random(24590));
    int prev = 64;
    var begins = new List<long>();
    int transitions = 0;
    for (long now = 0; now < 3600000; now += 17)
    {
      int frame = idle.Frame(now, tempo);
      if (frame < 64 || frame > 69)
        throw new Exception("bad frame");
      if (prev == 64 && frame != 64)
        begins.Add(now);
      if (frame != prev)
      {
        if (frame != prev + 1 && frame != 64)
          throw new Exception("unexpected eye jump");
        transitions++;
      }

      prev = frame;
    }

    var intervals = begins.Skip(1).Select((a, k) => a - begins[k]).ToArray();
    Console.WriteLine("tempo " + tempo + " blinks=" + begins.Count + " average " + intervals.Average().ToString("0.0") + "ms bounds " + intervals.Min() + ".." + intervals.Max());
    OK(intervals.Min() >= (tempo == 0 ? 2900 : tempo == 1 ? 4700 : 7250) && intervals.Max() <= (tempo == 0 ? 3100 : tempo == 1 ? 8750 : 12100), "timing " + tempo);
    OK(transitions >= begins.Count * 6 - 5 && transitions <= begins.Count * 6, "sequence " + tempo);
    int prevNap = 48, changes = 0;
    for (long now = 0; now < 60000; now += 60)
    {
      int current = IdleMotion.Nap(now, tempo);
      if (current < 48 || current > 51)
        throw new Exception("invalid sleep sprite");
      if (current != prevNap)
        changes++;
      prevNap = current;
    }

    OK(tempo == 0 ? changes > 50 : tempo == 1 ? changes >= 25 && changes <= 28 : changes >= 16 && changes <= 20, "nap pace " + tempo);
    if (tempo != 0)
      OK(idle.Frame(8800000, tempo) == 64, "no blink burst after suspend " + tempo);
  }

  static void Life(string dir)
  {
    var p = new Profile(dir);
    var life = new Character(p, new MagicBook(null), 0);
    OK(life.Tempo == 1 && life.nextIdle == 35500, "gentle default");
    for (int k = 0; k < 3; k++)
    {
      p.Set("tempo", k);
      long cursor = 0;
      for (int i = 0; i < 350; i++)
      {
        Habit h = (Habit)(1 + i % 16);
        life.Play(h, cursor, false);
        long gap = life.nextIdle - life.until;
        if (gap < (k == 0 ? 23000 : k == 1 ? 48000 : 85000) || gap > (k == 0 ? 57000 : k == 1 ? 98000 : 145000))
          throw new Exception("gap");
        if (k > 0 && h != Habit.Dizzy && h != Habit.Ash && life.until - life.began <= Character.lengths[(int)h])
          throw new Exception("length");
        if (life.Length(h, true) != Character.lengths[(int)h])
          throw new Exception("manual delayed");
        for (long tick = cursor; tick < life.until; tick += 65)
        {
          int frame = life.Pose(tick, 64, -1);
          if (frame < 0 || frame >= 192)
            throw new Exception("pose");
        }

        cursor = life.nextIdle;
        life.Clear();
      }

      OK(cursor > 0, "350 actions + cooldown + manual responsiveness " + k);
    }
  }

  static void Eyes(Gaze g)
  {
    var r = new Rectangle(100, 100, 192, 208);
    Point up = new Point(196, -80), corner = new Point(301, -60), right = new Point(462, 185), far = new Point(1120, 120);
    Action<Point, long> at = (point, ts) => Call(g, "GentleGaze", r, point, ts);
    Func<int> look = () => (int)Read(g, "lastLook");
    at(up, 0);
    OK(look() == 0, "fast initial look");
    for (int i = 1; i <= 60; i++)
      at(i % 2 == 0 ? up : corner, i * 15);
    OK(look() == 0, "ignore boundary jitter");
    at(corner, 920);
    at(corner, 1020);
    OK(look() == 1, "settled small move");
    at(right, 1060);
    OK(look() == 4, "deliberate large move");
    at(new Point(196, 175), 1080);
    OK(look() == 4, "hover does not reset");
    at(far, 1200);
    OK(look() == 4, "leave tolerance");
    at(far, 1370);
    OK(look() == -1, "return to idle");
    var desktop = new ToolStripMenuItem();
    Call(g, "IdleMenu", desktop);
    var options = (ToolStripMenuItem)desktop.DropDownItems[0];
    OK(options.DropDownItems.Count == 3 && ((ToolStripMenuItem)options.DropDownItems[1]).Checked, "menu default");
    options.DropDownItems[2].PerformClick();
    var profile = (Profile)Read(g, "profile");
    OK(new Profile(profile.Root).Num("tempo") == 2 && !((ToolStripMenuItem)options.DropDownItems[1]).Checked && ((ToolStripMenuItem)options.DropDownItems[2]).Checked, "persist relaxed mode");
    desktop.Dispose();
  }

  static void Contact(Skin skin, string dir)
  {
    using (var grid = new Bitmap(192 * 6, 208 * 2))
    using (var gfx = Graphics.FromImage(grid))
    {
      gfx.Clear(Color.FromArgb(51, 44, 75));
      int j = 0;
      foreach (int f in new[]
      {
        64,
        65,
        66,
        67,
        68,
        69,
        0,
        1,
        48,
        49,
        50,
        51
      }

      )
      {
        using (var a = skin.Render(f, new Size(192, 208)))
          gfx.DrawImageUnscaled(a, (j % 6) * 192, (j / 6) * 208);
        j++;
      }

      grid.Save(Path.Combine(dir, "idle-grid.png"));
    }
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
    string temp = Path.Combine(args[0], "Rest-" + Guid.NewGuid().ToString("N"));
    Blink(0);
    Blink(1);
    Blink(2);
    Life(Path.Combine(temp, "test"));
    using (var g = new Gaze(temp))
    {
      ((System.Windows.Forms.Timer)Read(g, "timer")).Stop();
      Eyes(g);
      Contact((Skin)Read(g, "skin"), args[0]);
    }

    Console.WriteLine("ALL " + n);
    return 0;
  }
}
