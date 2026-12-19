using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;

class LifeFilm
{
  const int W = 1280, H = 720, Fps = 30;
  static readonly Color Snow = Color.FromArgb(252, 249, 255), Violet = Color.FromArgb(199, 174, 255), Dim = Color.FromArgb(202, 196, 226);
  static readonly string[] title =
  {
    "小白的日常",
    "尾巴要藏起来啦",
    "眼冒金星",
    "拎起、滑翔与落座",
    "打字合拍与烟花",
    "龙焰绘画",
    "分身魔法",
    "冰晶龙息",
    "魔法失控",
    "星空降临",
    "契约星阵",
    "成长衣橱",
    "龙族变身"
  };
  static readonly string[] tip =
  {
    "空闲时，小白会整理头发、梳理鳞片，偶尔抱着尾巴打盹。",
    "短时间里连续逗三次尾巴，她会闹别扭。轻轻摸摸头就好。",
    "趁小白空闲，绕她快速画两圈。只停在身上不会跳。",
    "拎到屏幕上方松开，等她滑翔落地，坐在边缘晃晃腿。",
    "连击 12 拍点亮龙角。较长的 Codex 任务完成后会放烟花。",
    "移动鼠标带着火焰画画，短暂的光痕会自己消散。",
    "两只迷你小白绕着本体追逐，双击聊天说「分身」也能召唤。",
    "这一次换成了冰蓝色龙息，末端会开出一朵雪花。",
    "偶尔失手把自己熏黑，抖一抖又变白。可以在桌面设置里关闭。",
    "双击小白，对她说「看星星」，看她捧起一颗许愿星。",
    "好感达到 50 点，解锁契约星阵。施放时不消耗魔力。",
    "四套衣服可以搭配不同头饰。动作中会保留所选配色。",
    "随时可免费预览。完整变身需要 80 好感和 100 魔力。"
  };
  static readonly string[] paths =
  {
    "右键小白  ›  小白日常",
    "右键小白  ›  龙族魔法",
    "鼠标互动",
    "拖动小白",
    "工作陪伴",
    "更多魔法",
    "更多魔法",
    "更多魔法",
    "更多魔法  ›  失控演练",
    "更多魔法",
    "更多魔法",
    "成长衣橱  ›  换装衣橱",
    "更多魔法  ›  变身预览"
  };
  static readonly Spell[] modes =
  {
    Spell.None,
    Spell.None,
    Spell.None,
    Spell.None,
    Spell.None,
    Spell.Ink,
    Spell.Twins,
    Spell.Frost,
    Spell.Fizzle,
    Spell.Shower,
    Spell.Nova,
    Spell.None,
    Spell.Trial
  };
  static readonly int[] lengths =
  {
    135,
    108,
    117,
    129,
    148,
    121,
    116,
    108,
    98,
    98,
    114,
    136,
    228
  };
  static Character friend;
  static Flight flight;
  static int combo;
  static readonly Rectangle area = new Rectangle(0, 0, 1850, 1100);
  static Rectangle baseBox = new Rectangle(620, 240, 192, 208);
  static Color Tint(Color c, float alpha)
  {
    return Color.FromArgb((int)(Dragon.Cap(alpha) * 255), c);
  }

  static float Sin(float x)
  {
    return (float)Math.Sin(x);
  }

  static float Cos(float x)
  {
    return (float)Math.Cos(x);
  }

  static float E(float x)
  {
    return Dragon.Ease(x);
  }

  static Graphics Canvas(Bitmap b)
  {
    var g = Graphics.FromImage(b);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    return g;
  }

  static void Text(Graphics g, string s, int size, float x, float y, Color c, bool semibold = false)
  {
    using (var font = new Font("Microsoft YaHei UI", size, semibold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
    using (var brush = new SolidBrush(c))
      g.DrawString(s, font, brush, x, y, StringFormat.GenericTypographic);
  }

  static void Jewel(Graphics g, float x, float y, float r, Color c)
  {
    using (var brush = new SolidBrush(c))
    {
      g.FillPolygon(brush, new[] { new PointF(x - r, y), new PointF(x - r * .26f, y - r * .23f), new PointF(x, y - r), new PointF(x + r * .26f, y - r * .23f), new PointF(x + r, y), new PointF(x + r * .26f, y + r * .23f), new PointF(x, y + r), new PointF(x - r * .26f, y + r * .23f) });
    }
  }

  static void Pointer(Graphics g, float x, float y, float a, bool hit = false)
  {
    if (a <= 0)
      return;
    var state = g.Save();
    g.TranslateTransform(x, y);
    if (hit)
    {
      using (var ring = new Pen(Tint(Arcana.Aqua, a * .72f), 2.5f))
        g.DrawEllipse(ring, -12, -12, 24, 24);
    }

    using (var pen = new Pen(Tint(Color.FromArgb(40, 24, 70), a), 2f))
    using (var b = new SolidBrush(Tint(Snow, a)))
    {
      var corners = new PointF[]
      {
        new PointF(0, 0),
        new PointF(4, 31),
        new PointF(11, 24),
        new PointF(18, 36),
        new PointF(24, 32),
        new PointF(17, 20),
        new PointF(27, 18)
      };
      pen.LineJoin = LineJoin.Round;
      g.FillPolygon(b, corners);
      g.DrawPolygon(pen, corners);
    }

    g.Restore(state);
  }

  static Bitmap Background()
  {
    var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
    using (var g = Canvas(b))
    {
      using (var brush = new LinearGradientBrush(new Point(-98, -42), new Point(1378, 762), Color.FromArgb(29, 24, 53), Color.FromArgb(54, 39, 83)))
        g.FillRectangle(brush, 0, 0, W, H);
      var rnd = new Random(371);
      for (int i = 0; i < 74; i++)
      {
        float x = 47 + rnd.Next(1186), y = 108 + rnd.Next(418);
        float a = .09f + .26f * (float)rnd.NextDouble();
        if (i % 7 == 0)
          Jewel(g, x, y, 4 + (float)rnd.NextDouble() * 2, Tint(Violet, a));
        else
          using (var brush = new SolidBrush(Tint(Snow, a)))
            g.FillEllipse(brush, x, y, 2.6f, 2.6f);
      }

      Jewel(g, 76, 58, 16, Violet);
      Jewel(g, 88, 48, 5, Arcana.Aqua);
      Text(g, "小白", 29, 109, 37, Snow, true);
      using (var pen = new Pen(Tint(Violet, .4f), 1.4f))
        g.DrawLine(pen, 189, 47, 189, 70);
      using (var pen = new Pen(Tint(Violet, .23f), 1.1f))
        g.DrawLine(pen, 64, 551, 1216, 551);
    }

    return b;
  }

  static void Put(Graphics g, Bitmap bm, int x, int y, float a)
  {
    if (a > .997f)
      g.DrawImageUnscaled(bm, x, y);
    else if (a > .001f)
      using (var attr = new ImageAttributes())
      {
        var color = new ColorMatrix();
        color.Matrix33 = a;
        attr.SetColorMatrix(color);
        g.DrawImage(bm, new Rectangle(x, y, bm.Width, bm.Height), 0, 0, bm.Width, bm.Height, GraphicsUnit.Pixel, attr);
      }
  }

  static void Titles(Graphics g, int i, float progress, float alpha)
  {
    Text(g, paths[i], 23, 213, 43, Tint(Dim, alpha));
    Text(g, title[i], 43, 65, 571, Tint(Snow, alpha), true);
    Text(g, tip[i], 25, 67, 636, Tint(Dim, alpha));
    Text(g, (i + 1).ToString("00"), 26, 1128, 40, Snow, true);
    Text(g, " / 13", 23, 1165, 44, Violet);
    for (int k = 0; k < modes.Length; k++)
    {
      float x = 905 + k * 24;
      using (var p = new Pen(Tint(Violet, .29f), 4f))
      {
        p.StartCap = p.EndCap = LineCap.Round;
        g.DrawLine(p, x, 648, x + 15, 648);
      }

      float q = k < i ? 1 : k == i ? progress : 0;
      if (q > .01f)
        using (var p = new Pen(k == i ? Arcana.Aqua : Violet, 4f))
        {
          p.StartCap = p.EndCap = LineCap.Round;
          g.DrawLine(p, x, 648, x + q * 15, 648);
        }
    }
  }

  static Bitmap Art(Skin skin, Bitmap[] cache, int frame)
  {
    int index = frame + skin.outfit * 192;
    return cache[index] ?? (cache[index] = skin.Render(frame, new Size(430, 466)));
  }

  static void Frame(Skin skin, Dragon d, int i, int j, Graphics g, Bitmap stage, Bitmap[] cache)
  {
    float t = j / (float)Fps;
    long now = 10000 + (long)(1000 * t);
    int elapsed = (int)(now - 10000);
    float x = 450, y = 86, pointer = 0;
    bool click = false;
    float scale = 2.08f, dx = 640 - 96 * scale, dy = 312 - 104 * scale;
    int pose = 64;
    float alpha = E((j + 1) / 6f) * E((lengths[i] - j) / 6f);
    if (j == 0)
    {
      friend = new Character(new Profile(Path.Combine(Path.GetTempPath(), "xiaobai-preview-no-save-81f")), d.book, 10000);
      flight = new Flight();
      combo = 0;
      skin.outfit = skin.ornament = 0;
      if (modes[i] != Spell.None)
        d.Cast(modes[i], 10000, baseBox, area, new Point(1120, 346));
      if (i == 6)
        d.Twins(skin);
      if (i == 3)
        flight.Grab(new Point(630, 325), 10000);
    }

    switch (i)
    {
      case 0:
        if (j == 0)
        {
          friend.Play(Habit.Groom, now, true);
          friend.until = 12000;
        }

        if (j == 60)
        {
          friend.Play(Habit.Comb, now, true);
          friend.until = 14500;
        }

        pose = friend.Pose(now, 64, -1);
        break;
      case 1:
        x = 162 + 22 * Cos(t * 10f);
        y = 171 + 7 * Sin(t * 10f);
        pointer = E(t / .24f) * E((1.84f - t) / .35f);
        if (j == 52)
        {
          friend.Play(Habit.Pout, now, true);
          friend.until = 13600;
        }

        pose = j < 52 ? 113 + (int)Math.Round(4 * (.5f - .5f * Cos(t * 10))) : friend.Pose(now, 64, -1);
        break;
      case 2:
        float f = Math.Min(t, 1.67f) * 7.51f;
        x = 96 + 119 * Sin(f);
        y = 104 - 97 * Cos(f);
        pointer = E(t / .15f) * E((2f - t) / .31f);
        if (j == 49)
        {
          friend.Play(Habit.Dizzy, now, true);
          friend.until = 13900;
        }

        pose = j < 49 ? ((int)Math.Round(8 * f / Math.PI) + 16) % 16 : friend.Pose(now, 64, -1);
        break;
      case 3:
        scale = 1.4f;
        float k = E(t / 1.25f);
        dx = 345 + 234 * k - 83 * Sin(t * 4.49f);
        dy = 260 - 183 * k;
        x = 96;
        y = 51;
        pointer = E(t / .16f) * E((1.48f - t) / .27f);
        click = t > .22f && t < 1.31f;
        flight.Track(new Point((int)dx, (int)dy), now, 265);
        pose = t < .22f ? 64 : flight.Suspension(now, 10220, 72);
        if (j == 39)
        {
          var start = new Rectangle((int)dx, (int)dy, 269, 291);
          var landing = start;
          landing.Y = 262;
          flight.Start(new Companion.Target { bounds = start, solo = true, pid = -1 }, start, landing, new Rectangle(0, 0, W, H), now, false);
        }

        if (j >= 39)
        {
          var r = flight.At(now);
          dx = r.X;
          dy = r.Y;
          pose = now >= flight.finish ? 152 + (int)((now - flight.finish) / 310 % 4) : flight.Sprite(now);
        }

        break;
      case 4:
        if (elapsed >= combo * 162 && combo < 14)
        {
          d.Beat(now, true);
          combo++;
        }

        if (j == 76)
          d.celebrate = now;
        if (j >= 76)
          pose = Gaze.Frame(Mode.Happy, elapsed - 2534);
        break;
      case 5:
        dx = 53;
        dy = 95;
        scale = 2;
        float a = 6.2831853f * (t * .49f - .04f), s = Sin(a);
        x = 393 + 93 * s * s * s;
        y = 103 - 5.2f * (13 * Cos(a) - 5 * Cos(2 * a) - 2 * Cos(3 * a) - Cos(4 * a));
        pointer = E(t / .22f) * E((4.02f - t) / .35f);
        break;
      case 7:
        dx = 78;
        dy = 100;
        scale = 2;
        x = 475;
        y = 86 + 20 * Sin(t * 2);
        break;
      case 10:
        scale = 1.75f;
        dx = 640 - 96 * scale;
        dy = 311 - 104 * scale;
        break;
      case 11:
        break;
    }

    var mouse = new Point(baseBox.X + (int)x, baseBox.Y + (int)y);
    d.Step(now, mouse, baseBox, area, false);
    if (i == 12)
    {
      scale = d.Grown ? 2.22f : 1.58f;
      dx = 640 - 96 * scale;
      dy = 516 - 202 * scale;
    }

    if (d.Casting || d.RhythmScene && i == 4 && j < 76)
      pose = d.Pose(pose);
    using (var canvas = Canvas(stage))
    {
      canvas.Clear(Color.Transparent);
      if (i == 11)
      {
        for (int l = 0; l < 4; l++)
        {
          skin.outfit = skin.ornament = l;
          float phase = t - l * .29f, q = E(phase / .44f);
          if (q <= 0)
            continue;
          int slot = (int)(Math.Max(0, phase) * 1000) % 2700;
          pose = slot < 2010 ? 64 : slot < 2140 ? 65 : slot < 2250 ? 66 : slot < 2370 ? 67 : 68;
          int w = 314, h = 340, cy = (int)(102 + 31 * (1 - q));
          int centre = 200 + l * 292;
          var rect = new Rectangle(centre - w / 2, cy, w, h);
          using (var attr = new ImageAttributes())
          {
            var m = new ColorMatrix();
            m.Matrix33 = q;
            attr.SetColorMatrix(m);
            var art = Art(skin, cache, pose);
            canvas.DrawImage(art, rect, 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, attr);
          }

          Text(canvas, PlayCard.dresses[l], 23, centre - 46, 451, Tint(Snow, q));
        }
      }
      else
      {
        var state = canvas.Save();
        canvas.TranslateTransform(dx, dy);
        canvas.ScaleTransform(scale, scale);
        Arcana.Behind(canvas, d);
        var art = Art(skin, cache, pose);
        using (var attr = new ImageAttributes())
        {
          var m = new ColorMatrix();
          m.Matrix33 = d.Opacity() / 255f;
          attr.SetColorMatrix(m);
          canvas.DrawImage(art, new Rectangle(0, 0, 192, 208), 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, attr);
        }

        Arcana.Front(canvas, d);
        if (d.FarLayer)
        {
          canvas.TranslateTransform(d.orbit.X - baseBox.X, d.orbit.Y - baseBox.Y);
          Arcana.Remote(canvas, d);
        }

        canvas.Restore(state);
        Pointer(canvas, dx + x * scale, dy + y * scale, pointer, click);
      }
    }

    if (i == 9 || i == 4 || i == 10)
    {
      using (var shade = Canvas(stage))
      {
        shade.CompositingMode = CompositingMode.SourceCopy;
        shade.FillRectangle(Brushes.Transparent, 0, 0, W, 71);
        shade.FillRectangle(Brushes.Transparent, 0, 550, W, H - 550);
      }

      var bounds = new Rectangle(0, 0, W, H);
      var data = stage.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
      try
      {
        var row = new byte[W * 4];
        for (int lineY = 71; lineY < 550; lineY++)
        {
          if (lineY > 118 && lineY < 508)
            continue;
          var ptr = IntPtr.Add(data.Scan0, lineY * data.Stride);
          Marshal.Copy(ptr, row, 0, row.Length);
          float k = E((lineY - 71) / 48f) * E((550 - lineY) / 42f);
          for (int h = 0; h < row.Length; h++)
            row[h] = (byte)(row[h] * k);
          Marshal.Copy(row, 0, ptr, row.Length);
        }
      }
      finally
      {
        stage.UnlockBits(data);
      }
    }

    Put(g, stage, 0, 0, alpha);
    Titles(g, i, j / (float)lengths[i], alpha);
  }

  static void Send(Stream target, Bitmap surface, byte[] data)
  {
    var b = surface.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
    try
    {
      Marshal.Copy(b.Scan0, data, 0, data.Length);
    }
    finally
    {
      surface.UnlockBits(b);
    }

    target.Write(data, 0, data.Length);
  }

  [STAThread]
  static int Main(string[] args)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    string dir = args[0];
    bool render = args.Length > 1;
    var cached = new Bitmap[768];
    var bytes = new byte[W * H * 4];
    using (var ff = new Process())
    using (var skin = new Skin())
    using (var bg = Background())
    using (var canvas = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
    using (var stage = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
    {
      if (render)
      {
        ff.StartInfo = new ProcessStartInfo(args[1], "-v error -y -f rawvideo -pixel_format bgra -video_size 1280x720 -framerate 30 -i pipe:0 -an -c:v libx264 -crf 16 -preset fast -threads 3 -pix_fmt yuv420p -movflags +faststart \"" + Path.Combine(dir, "life.mp4") + "\"")
        {
          CreateNoWindow = true,
          UseShellExecute = false,
          RedirectStandardInput = true,
          WindowStyle = ProcessWindowStyle.Hidden
        };
        ff.Start();
      }

      int count = 0;
      for (int i = 0; i < modes.Length; i++)
      {
        var b = new MagicBook(null);
        b.affection = 80;
        var d = new Dragon(b);
        for (int j = 0; j < lengths[i]; j++)
        {
          using (var g = Canvas(canvas))
          {
            g.DrawImageUnscaled(bg, 0, 0);
            Frame(skin, d, i, j, g, stage, cached);
          }

          int snap = new[]
          {
            95,
            81,
            77,
            62,
            96,
            59,
            62,
            50,
            24,
            54,
            50,
            80,
            94
          }[i];
          if (j == snap)
            canvas.Save(Path.Combine(dir, "life-scene" + i + ".png"), ImageFormat.Png);
          if (render)
            Send(ff.StandardInput.BaseStream, canvas, bytes);
          count++;
          if (!render && j == snap)
            break;
        }

        d.ReleaseTwins();
        Console.WriteLine(i + " frame=" + count);
      }

      foreach (var b in cached)
        if (b != null)
          b.Dispose();
      if (render)
      {
        ff.StandardInput.Close();
        ff.WaitForExit();
        return ff.ExitCode;
      }

      return 0;
    }
  }
}
