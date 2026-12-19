using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class LifeCheck
{
  static int n;
  static void OK(bool item, string name)
  {
    if (!item)
      throw new Exception(name);
    n++;
  }

  static string dir;
  static string Scratch()
  {
    return Path.Combine(dir, "test-" + Guid.NewGuid().ToString("N"));
  }

  static void Basics()
  {
    var path = Scratch();
    var a = new Profile(path);
    var b = new MagicBook(null);
    var c = new Character(a, b, 0);
    c.Clock(1000);
    c.Clock(2100);
    OK(c.total == 1, "duration");
    c.Notice("逗逗尾巴", 3000);
    c.Notice("逗逗尾巴", 7500);
    OK(c.feeling == Feeling.Hurt, "two tails hurt");
    c.Notice("逗逗尾巴", 10000);
    OK(c.feeling == Feeling.Sulking, "three tails angry");
    c.Notice("摸摸头", 11400);
    OK(c.tailCount == 0 && c.feeling == Feeling.Shy, "soothe");
    c.Decide(12000, 8, false, false);
    OK(c.action == Habit.Greet, "morning");
    foreach (Habit h in Enum.GetValues(typeof(Habit)))
    {
      if (h == Habit.None)
        continue;
      c.Play(h, 20000, true);
      for (long t = 20000; t < c.until; t += 53)
      {
        int frame = c.Pose(t, 64, -1);
        OK(frame > 0 && frame < 192, "frame " + frame);
      }
    }

    c.Close();
    var q = new Profile(path);
    OK(q.Num("total") == 1 && q.Num("days") == 1, "stats persisted");
    var play = new MousePlay();
    var r = new Rectangle(300, 750, 192, 208);
    var area = new Rectangle(0, 0, 1600, 1000);
    bool dizzy = false;
    for (int i = 0; i < 65; i++)
    {
      double f = i * Math.PI / 16;
      dizzy |= play.Around(r, new Point(396 + (int)(127 * Math.Sin(f)), 852 + (int)(127 * Math.Cos(f))), 15000 + 30 * i);
    }

    OK(dizzy, "two circles");
    play.Break(20000);
    OK(!play.Around(r, new Point(396, 850), 20001), "hover not dizzy");
    var p = new Point(396, 850);
    OK(!play.Reach(r, p, 24500) && play.Reach(r, p, 26700) && !play.Reach(r, p, 26850), "grab cooldown");
    var flight = new Flight();
    var high = r;
    high.Y = 55;
    var land = r;
    land.Y = 792;
    var target = new Companion.Target
    {
      bounds = r,
      solo = true,
      pid = -1
    };
    OK(Flight.HighEnough(r, high, area) && !Flight.HighEnough(r, land, area), "drop decision");
    flight.Start(target, high, land, area, 50000, false);
    int prior = high.Y;
    for (long t = 50000; t <= flight.finish; t += 13)
    {
      var where = flight.At(t);
      OK(area.Contains(where) && where.Y >= prior, "smooth glide");
      prior = where.Y;
    }

    OK(flight.At(flight.finish) == land, "lands");
    flight.Grab(p, 0);
    for (int i = 1; i < 18; i++)
      flight.Track(new Point(396 + i * 14, 850), 20 * i, 192);
    OK(flight.Suspension(360, 0, 72) == 160, "inertia");
    Console.WriteLine("mood, gestures, glide, stats passed " + n);
  }

  static void Extra()
  {
    var a = new Rectangle(0, 0, 1920, 1200);
    var r = new Rectangle(720, 415, 192, 208);
    var b = new MagicBook(null);
    var d = new Dragon(b);
    var p = new Point(1041, 488);
    OK(!d.Cast(Spell.Ascend, 30, r, a, p) && !d.Cast(Spell.Nova, 60, r, a, p) && b.mana == 100, "unlock rules");
    b.affection = 80;
    OK(d.Cast(Spell.Ascend, 100, r, a, p) && b.mana == 0, "adult cost");
    d.Step(1250, p, r, a, false);
    OK(d.Grown && d.Pose(64) == 164 && d.Larger(r).Height > 300, "adult frame");
    using (var skin = new Skin())
    using (var sheet = new Bitmap(1100, 1160))
    using (var g = Graphics.FromImage(sheet))
    {
      g.Clear(Color.FromArgb(35, 31, 58));
      g.SmoothingMode = SmoothingMode.AntiAlias;
      d.Twins(skin);
      var spells = new[]
      {
        Spell.Twins,
        Spell.Frost,
        Spell.Ink,
        Spell.Shower,
        Spell.Fizzle,
        Spell.Trial,
        Spell.Nova,
        Spell.Ascend
      };
      for (int i = 0; i < spells.Length; i++)
      {
        b.mana = 100;
        OK(d.Cast(spells[i], 3000, r, a, p), "play spell");
        int duration = new[]
        {
          1230,
          1300,
          1820,
          2210,
          648,
          3280,
          1440,
          5130
        }[i];
        for (int j = 0; j < duration; j += 24)
        {
          double f = j * .0067;
          p = new Point(1041 + (int)(82 * Math.Cos(f)), 504 + (int)(60 * Math.Sin(f * 1.76)));
          d.Step(3000 + j, p, r, a, false);
        }

        var state = g.Save();
        int x = i % 2 * 550, y = i / 2 * 290;
        g.SetClip(new Rectangle(x, y, 550, 290));
        g.TranslateTransform(x + (i == 1 || i == 2 ? 17 : 179), y + 40);
        if (d.Grown)
        {
          g.TranslateTransform(-38, -38);
          g.ScaleTransform(1.37f, 1.37f);
        }

        Arcana.Behind(g, d);
        using (var big = skin.Render(d.Pose(64), new Size(384, 416)))
          g.DrawImage(big, new Rectangle(0, 0, 192, 208));
        Arcana.Front(g, d);
        if (d.FarLayer)
        {
          g.TranslateTransform(d.orbit.X - r.Left, d.orbit.Y - r.Top);
          Arcana.Remote(g, d);
        }

        g.Restore(state);
      }

      d.ReleaseTwins();
      sheet.Save(Path.Combine(dir, "magic-new.png"));
    }

    Console.WriteLine("extra spell rules passed");
  }

  static void Wardrobe()
  {
    using (var skin = new Skin())
    using (var sheet = new Bitmap(1152, 832))
    using (var g = Graphics.FromImage(sheet))
    {
      g.Clear(Color.FromArgb(48, 39, 71));
      var poses = new[]
      {
        64,
        66,
        4,
        20,
        54,
        158
      };
      for (int j = 0; j < 4; j++)
      {
        skin.outfit = j;
        skin.ornament = j;
        for (int i = 0; i < 6; i++)
          using (var b = skin.Render(poses[i], new Size(192, 208)))
            g.DrawImageUnscaled(b, i * 192, j * 208);
      }

      sheet.Save(Path.Combine(dir, "closet.png"));
    }
  }

  static void Art()
  {
    using (var skin = new Skin())
    using (var sheet = new Bitmap(960, 1040))
    using (var g = Graphics.FromImage(sheet))
    {
      g.Clear(Color.FromArgb(52, 43, 73));
      var modes = new[]
      {
        128,
        130,
        134,
        135,
        138,
        139,
        140,
        142,
        143,
        145,
        146,
        148,
        150,
        151,
        152,
        153,
        155,
        156,
        158,
        160,
        162,
        170,
        174,
        88,
        92
      };
      for (int i = 0; i < modes.Length; i++)
      {
        using (var b = skin.Render(modes[i], new Size(192, 208)))
          g.DrawImageUnscaled(b, i % 5 * 192, i / 5 * 208);
      }

      sheet.Save(Path.Combine(dir, "poses.png"));
    }
  }

  [STAThread]
  static int Main(string[] args)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    if (args[0] == "--restore")
    {
      PetMask.Recovery();
      return 0;
    }

    dir = args[0];
    try
    {
      Basics();
      Art();
      Extra();
      Wardrobe();
      Console.WriteLine("PASS " + n);
      return 0;
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex);
      return 1;
    }
  }
}
