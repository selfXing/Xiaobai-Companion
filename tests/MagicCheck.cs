using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class MagicCheck
{
  static int tests;
  static void Assert(bool pass, string name)
  {
    if (!pass)
      throw new Exception(name);
    tests++;
  }

  internal static readonly Rectangle area = new Rectangle(0, 0, 1920, 1200), box = new Rectangle(716, 480, 192, 208);
  static readonly Point hand = new Point(1073, 534);
  static readonly Point center = new Point(812, 577);
  static void Rules(string dir)
  {
    var path = Path.Combine(dir, "book-" + Guid.NewGuid().ToString("N"), "magic.ini");
    var b = new MagicBook(path);
    Assert(b.mana == 100 && b.rhythm && !b.gentle && b.Stars == 0, "defaults");
    Assert(b.Awaken() && !b.Awaken() && b.mana == 0, "limited awakening");
    b.Gain(5);
    b.Stroke();
    b.gentle = true;
    b.rhythm = false;
    for (int i = 0; i < 9; i++)
      Assert(!b.FeedRhythm(), "not ready");
    Assert(b.Stars == 4 && !b.UseHeart() && b.energy == 9, "half star");
    Assert(b.FeedRhythm() && b.Heart, "heart armed");
    b.SaveOptions();
    b = new MagicBook(path);
    Assert(b.mana == 7 && b.gentle && !b.rhythm && b.affection == 1 && b.Heart, "persist");
    Assert(b.UseHeart() && !b.UseHeart() && new MagicBook(path).energy == 0, "single use");
    b.Gain(999);
    Assert(b.mana == 100, "cap");
    var d = new Dragon(b);
    Assert(Dragon.FireFor(0) == Spell.Spark && Dragon.FireFor(449) == Spell.Spark && Dragon.FireFor(450) == Spell.Breath && Dragon.FireFor(2299) == Spell.Breath && Dragon.FireFor(2300) == Spell.Sneeze, "hold choices");
    Assert(d.Cast(Spell.Awaken, 60, box, area, hand) && !d.Cast(Spell.Awaken, 70, box, area, hand) && d.spell == Spell.Awaken, "energy rules");
    d.Step(9559, center, box, area, false);
    Assert(d.Casting, "last wake frame");
    d.Step(9560, center, box, area, false);
    Assert(!d.Casting, "awake finishes");
    d.Work(11000, true, true);
    for (long t = 11100; t <= 71000; t += 100)
      d.Work(t, true, true);
    Assert(b.mana == 2, "per minute");
    var job = new Job();
    job.Apply("event_msg", "task_started", "", 71200);
    job.Apply("event_msg", "task_complete", "", 71400);
    job.Apply("event_msg", "turn_complete", "", 72000);
    d.Work(72200, false, true);
    Assert(b.mana == 14, "one task reward");
    d.Work(72400, false, true);
    Assert(b.mana == 14, "no repeat");
    job.Apply("event_msg", "task_started", "", 72500);
    job.Apply("event_msg", "task_failed", "", 72600);
    d.Work(72700, false, true);
    Assert(b.mana == 14, "failed tasks");
    for (long t = 73000; t < 1873000; t += 100)
      d.Work(t, true, true);
    Assert(d.RestDue, "stretch");
    d.Rested();
    Assert(!d.RestDue, "stretch resets");
    var r = d.rhythm;
    Assert(!r.Observe(1, center, false, 0), "initial");
    Assert(!r.Observe(2, center, false, 200) && !r.Observe(3, center, false, 320) && r.Observe(4, center, false, 440), "three pulses");
    Assert(!r.Observe(4, center, false, 580) && !r.Observe(5, hand, false, 700) && !r.Observe(6, hand, true, 940), "movement or click");
    Assert(!r.Observe(7, hand, false, 1100) && !r.Observe(8, hand, false, 1300) && !r.Observe(9, hand, false, 1500) && r.Observe(10, hand, false, 1610), "debounce");
    Assert(!r.Observe(11, hand, false, 2280), "break");
    for (int i = 0; i < 10; i++)
      d.Beat(2190 + i * 130, true);
    Assert(b.Heart && d.strength == 7, "typing earns");
    d.Step(3450, center, box, area, false);
    Assert(d.Pose(64) >= 20 && d.Pose(64) < 24, "keyboard follows");
    d.Step(3520, center, box, area, true);
    Assert(d.Pose(26) == 26 && d.rhythmOnly, "work always first");
    d.Step(4790, center, box, area, false);
    Assert(d.Pose(64) == 2, "looks up");
    d.Step(5180, center, box, area, false);
    Assert(d.Pose(64) == 62, "offers star");
    d.Step(6150, center, box, area, false);
    Assert(!d.Active, "typing stop");
    d.Cast(Spell.Sneeze, 6250, box, area, hand);
    Assert(b.Heart && !d.bonus, "sneeze retains stars");
    d.Cast(Spell.Breath, 6850, box, area, hand);
    Assert(!b.Heart && d.bonus, "breath consumes");
    d.Cast(Spell.Spark, 7050, box, area, hand);
    Assert(!d.bonus, "one use");
    d.Cast(Spell.Demo, 9100, box, area, hand);
    d.Step(12110, center, box, area, false);
    Assert(d.beats == 16 && b.energy == 0, "demo free");
    d.Cast(Spell.Guard, 12530, box, area, center);
    Assert(d.Tap(center, box, 12620) && d.impact == new PointF(96, 97), "shield ripple");
    d.Cast(Spell.Comets, 14000, box, area, hand);
    d.Step(14250, hand, box, area, false);
    Assert(d.orbit.X > 820 && d.Tap(center, box, 14290) && d.recall == 14290, "summon");
    d.Step(15200, hand, box, area, false);
    Assert(d.orbit.X == 812, "recall");
    d.Cast(Spell.Warp, 16100, box, area, hand);
    d.Step(18280, center, box, area, false);
    Assert(d.Opacity() == 0 && d.Tap(center, box, 18285) && !d.Casting, "cancel");
    var remote = new Rectangle(-1280, -200, 1280, 900);
    foreach (var p in new[]
    {
      new Point(-1279, -199),
      new Point(-1, 699),
      new Point(-620, 165)
    }

    )
    {
      var dest = new Rectangle(Dragon.Landing(box, remote, p), box.Size);
      Assert(remote.Contains(dest) && !dest.Contains(p), "negative screens and edges");
    }

    d.Cast(Spell.Breath, 19310, new Rectangle(1715, 1, 192, 208), area, new Point(1900, 1));
    Assert(d.left, "avoid edge");
    float maxReach = d.reach;
    d.ScaleFire(480);
    Assert(d.reach < maxReach * .84 && d.power < .42, "shorter hold shorter flame");
    d.Cast(Spell.Breath, 19440, new Rectangle(1715, 1, 192, 208), area, new Point(1900, 1));
    d.ScaleFire(1620);
    Assert(d.reach == maxReach && d.power == 1, "full charge");
    d.Reset();
    Assert(d.Touch(new Point(140, 176), 20000) == Spell.Tail && d.Touch(new Point(140, 176), 24900) == Spell.None, "tail once");
    d.BreakTouch();
    int count = 0;
    int k = 0;
    foreach (int x in new[]
    {
      67,
      88,
      115,
      97,
      80,
      95,
      112
    }

    )
    {
      if (d.Touch(new Point(x, 58), 25500 + 95 * k++) == Spell.Cuddle)
        count++;
    }

    Assert(count == 1, "deliberate rub");
    d.Affection(26930);
    d.Affection(28530);
    Assert(d.Nuzzle && b.affection == 3, "nuzzle");
    Console.WriteLine("rules passed " + tests);
  }

  static void Configure(Graphics g)
  {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
  }

  internal static void Composite(Graphics g, Skin skin, Dragon d)
  {
    var state = g.Save();
    Arcana.Behind(g, d);
    using (var bm = skin.Render(d.Pose(64), new Size(192, 208)))
    {
      if (d.Opacity() >= 255)
        g.DrawImageUnscaled(bm, 0, 0);
      else
        using (var attr = new ImageAttributes())
        {
          var cm = new ColorMatrix();
          cm.Matrix33 = d.Opacity() / 255f;
          attr.SetColorMatrix(cm);
          g.DrawImage(bm, new Rectangle(0, 0, 192, 208), 0, 0, 192, 208, GraphicsUnit.Pixel, attr);
        }
    }

    Arcana.Front(g, d);
    if (d.spell == Spell.Comets || d.spell == Spell.Warp && !d.warped)
    {
      g.TranslateTransform(d.spell == Spell.Comets ? d.orbit.X - d.box.X : d.destination.X - d.box.X, d.spell == Spell.Comets ? d.orbit.Y - d.box.Y : d.destination.Y - d.box.Y);
      Arcana.Remote(g, d);
    }

    g.Restore(state);
  }

  static void Visual(string dir)
  {
    using (var skin = new Skin())
    {
      Spell[] modes =
      {
        Spell.Breath,
        Spell.Spark,
        Spell.Breath,
        Spell.Sneeze,
        Spell.Guard,
        Spell.Awaken,
        Spell.Comets,
        Spell.Warp,
        Spell.Cuddle,
        Spell.Tail,
        Spell.Demo,
        Spell.Stretch
      };
      int[] times =
      {
        930,
        561,
        2480,
        1310,
        1270,
        2770,
        1340,
        912,
        1320,
        800,
        2300,
        770
      };
      using (var outp = new Bitmap(1100, 1608))
      using (var g = Graphics.FromImage(outp))
      {
        Configure(g);
        for (int i = 0; i < modes.Length; i++)
        {
          int x = i % 2 * 550, y = i / 2 * 268;
          using (var fill = new SolidBrush(i % 2 == 0 ? Color.FromArgb(245, 245, 252) : Color.FromArgb(34, 28, 54)))
            g.FillRectangle(fill, x, y, 550, 268);
          var b = new MagicBook(null);
          if (i == 2)
            b.energy = 10;
          b.affection = 8;
          var d = new Dragon(b);
          var p = new Point(box.Left + 285, box.Top + 81);
          d.Cast(modes[i], 12000, box, area, p);
          for (int t = 0; t < times[i]; t += 25)
            d.Step(12000 + t, p, box, area, false);
          d.Step(12000 + times[i], p, box, area, false);
          var state = g.Save();
          g.SetClip(new Rectangle(x, y, 550, 268));
          g.TranslateTransform(x + (i < 4 || i == 6 || i == 7 ? 13 : 178), y + 26);
          Composite(g, skin, d);
          g.Restore(state);
        }

        outp.Save(Path.Combine(dir, "check.png"), ImageFormat.Png);
      }

      using (var outp = new Bitmap(900, 418))
      using (var g = Graphics.FromImage(outp))
      {
        Configure(g);
        g.Clear(Color.FromArgb(69, 55, 112));
        for (int i = 0; i < 3; i++)
          using (var b = skin.Render(113 + 2 * i, new Size(384, 416)))
            g.DrawImageUnscaled(b, i * 300 - 35, 0);
        outp.Save(Path.Combine(dir, "tail.png"));
      }

      using (var outp = new Bitmap(1030, 850))
      using (var g = Graphics.FromImage(outp))
      {
        Configure(g);
        g.Clear(Color.FromArgb(69, 55, 112));
        for (int i = 0; i < 6; i++)
          using (var b = skin.Render(new[] { 4, 12, 64, 20, 52, 54 }[i], new Size(384, 416)))
            g.DrawImageUnscaled(b, i % 3 * 340 - 22, i / 3 * 420);
        outp.Save(Path.Combine(dir, "details.png"));
      }
    }
  }

  static void Edges(string dir)
  {
    using (var art = new Bitmap(470, 256, PixelFormat.Format32bppPArgb))
    using (var g = Graphics.FromImage(art))
    using (var skin = new Skin())
    {
      Configure(g);
      g.TranslateTransform(139, 24);
      foreach (int x in new[]
      {
        0,
        18,
        50,
        60,
        1640,
        1664,
        1700,
        1728
      }

      )
      {
        var d = new Dragon(new MagicBook(null));
        Rectangle b = new Rectangle(x, 120, 192, 208);
        d.Cast(Spell.Awaken, 15000, b, area, hand);
        for (int t = 0; t <= 9500; t += 213)
        {
          g.Clear(Color.Transparent);
          d.Step(15000 + t, hand, b, area, false);
          Arcana.Behind(g, d);
          g.Flush();
          int column = x < 600 ? 138 - x : 139 + 1920 - x;
          if (column < 0 || column >= art.Width)
            continue;
          bool clipped = false;
          for (int y = 0; y < art.Height; y++)
            if (art.GetPixel(column, y).A > 5)
            {
              clipped = true;
              break;
            }

          Assert(!clipped, "wings cropped x=" + x + " t=" + t);
        }

        if (x == 1664 || x == 1728)
        {
          g.Clear(Color.FromArgb(31, 25, 53));
          d.Cast(Spell.Awaken, 16000, b, area, hand);
          d.book.mana = 100;
          d.Cast(Spell.Awaken, 16000, b, area, hand);
          d.Step(18200, hand, b, area, false);
          Composite(g, skin, d);
          g.DrawLine(Pens.Gray, 1920 - x, 0, 1920 - x, 210);
          art.Save(Path.Combine(dir, "edge" + x + ".png"));
        }
      }
    }

    Console.WriteLine("wing limits passed");
  }

  static void Storage(string dir)
  {
    string folder = Path.Combine(dir, "save-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    string path = Path.Combine(folder, "magic.ini"), stars = Path.Combine(folder, "stars.ini");
    string old = "146\r\n8\r\n3\r\n2\r\n1\r\n0\r\n";
    File.WriteAllText(stars, old);
    var b = new MagicBook(path);
    var d = new Dragon(b);
    var r = d.rhythm;
    b.Awaken();
    var p = new Point(87, 91);
    for (int i = 0; i < 14; i++)
    {
      long t = 3000 + 190 * i;
      if (r.Observe((uint)(i + 1), p, false, t))
        d.Beat(t, true);
    }

    b.Flush(true);
    b = new MagicBook(path);
    Assert(b.mana == 2 && b.Heart && File.ReadAllText(stars) == old, "rhythm independent");
    d = new Dragon(b);
    d.Cast(Spell.Spark, 7000, box, area, hand);
    Assert(d.bonus && new MagicBook(path).energy == 0 && File.ReadAllText(stars) == old, "heart persistence");
    b.Stroke();
    b.Gain(7);
    b.gentle = true;
    b.rhythm = false;
    b.SaveOptions();
    b = new MagicBook(path);
    Assert(b.affection == 1 && b.mana == 11 && b.gentle && !b.rhythm && File.ReadAllText(stars) == old, "relaunch");
    Console.WriteLine("independent files passed");
  }

  static void Perf()
  {
    var clock = new Stopwatch();
    int count = 0;
    using (var b = new Bitmap(624, 364, PixelFormat.Format32bppPArgb))
    using (var g = Graphics.FromImage(b))
    {
      Configure(g);
      g.TranslateTransform(100, 70);
      using (var frameSkin = new Skin())
        foreach (bool gentle in new[]
        {
          false,
          true
        }

        )
          foreach (Spell mode in Enum.GetValues(typeof(Spell)))
          {
            var book = new MagicBook(null);
            book.gentle = gentle;
            book.energy = 10;
            book.affection = 80;
            var d = new Dragon(book);
            d.Cast(mode, 3000, box, area, hand);
            if (mode == Spell.Twins)
              d.Twins(frameSkin);
            if (mode == Spell.None)
              d.charging = 3000;
            int n = 0;
            clock.Reset();
            clock.Start();
            for (long t = 3000; t <= (mode == Spell.None ? 6000 : d.end); t += 57)
            {
              d.Step(t, hand, box, area, false);
              g.Clear(Color.Transparent);
              Arcana.Behind(g, d);
              Arcana.Front(g, d);
              Arcana.Remote(g, d);
              int i = d.Pose(64);
              Assert(i >= 0 && i < 192, "pose index");
              count++;
              n++;
            }

            clock.Stop();
            d.ReleaseTwins();
            if (!gentle)
              Console.WriteLine(mode + " frames=" + n + " ms/frame=" + (clock.Elapsed.TotalMilliseconds / n).ToString("0.00"));
          }
    }

    Console.WriteLine("frames passed " + count);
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

    try
    {
      if (args.Length > 1 && args[1] == "render")
      {
        Visual(args[0]);
        return 0;
      }

      Rules(args[0]);
      Storage(args[0]);
      Visual(args[0]);
      Edges(args[0]);
      Perf();
      Console.WriteLine("PASS " + tests);
      return 0;
    }
    catch (Exception e)
    {
      Console.WriteLine(e);
      return 1;
    }
  }
}
