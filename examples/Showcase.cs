using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;

class Showcase
{
  const int W = 1280, H = 720, Fps = 30;
  static readonly Color Paper = Color.FromArgb(251, 248, 255), Lilac = Color.FromArgb(212, 195, 248), Muted = Color.FromArgb(191, 183, 214), Gold = Color.FromArgb(255, 222, 156);
  static readonly string[] section =
  {
    "连续语聊",
    "说话表情",
    "性格与记忆",
    "月光小窝",
    "月光小窝"
  };
  static readonly string[] titles =
  {
    "小白在听",
    "藏不住的开心",
    "还记得那天吗",
    "一起回窝吧",
    "睡醒以后"
  };
  static readonly string[] nav =
  {
    "双击小白    ›    语聊    ›    只用本机",
    "双击小白    ›    声线    ›    试听",
    "双击小白    ›    性格  /  记忆",
    "右键小白    ›    月光小窝",
    "轻点窝里的小白    ›    叫她起床"
  };
  static readonly string[] sub =
  {
    "叫一声「小白」，等她侧耳再说。",
    "笑起来眯着眼，害羞时红了脸。",
    "点过「记住」的约定，她会来问候。",
    "摆好喜欢的玩偶，捧起一颗星云。",
    "揉揉眼睛，伸个懒腰，梳梳小尾巴。"
  };
  static readonly string[] spoken =
  {
    "我在呢，今天有什么好消息呀？",
    "太棒啦，恭喜你！小尾巴都要翘起来了。",
    "昨天的面试还顺利吗？我在听呢。",
    "",
    ""
  };
  static readonly List<VoiceEnvelope> envelopes = new List<VoiceEnvelope>();
  static readonly int[] frames = new int[5], begin = new int[5], startWords = new int[5], lastWord = new int[5];
  static int length;
  static float E(double u)
  {
    return Dragon.Ease((float)u);
  }

  static void Sound(string dir, string root)
  {
    using (var wave = new MemoryStream())
    using (var tts = new VoiceLink(root))
    {
      for (int k = 0; k < 5; k++)
      {
        begin[k] = length;
        int lead = k == 0 ? 1360 : 590;
        startWords[k] = lead;
        if (k < 3)
        {
          wave.SetLength((long)length * 1600 + lead * 48);
          wave.Position = wave.Length;
          tts.RenderForCheck(spoken[k], VoiceLink.DefaultVoice, pcm =>
          {
            envelopes.Add(new VoiceEnvelope(pcm, wave.Position / 48));
            wave.Write(pcm, 44, pcm.Length - 44);
          });
          lastWord[k] = (int)(wave.Length / 48) - length * 1000 / Fps;
          frames[k] = (int)Math.Ceiling((lastWord[k] + 970) * Fps / 1000.0);
        }
        else
          frames[k] = (k == 3 ? 172 : 354);
        length += frames[k];
        wave.SetLength(length * 1600L);
      }

      using (var output = new BinaryWriter(File.Create(Path.Combine(dir, "showcase.wav"))))
      {
        int n = (int)wave.Length;
        output.Write(0x46464952);
        output.Write(n + 36);
        output.Write(0x45564157);
        output.Write(0x20746D66);
        output.Write(16);
        output.Write((short)1);
        output.Write((short)1);
        output.Write(24000);
        output.Write(48000);
        output.Write((short)2);
        output.Write((short)16);
        output.Write(0x61746164);
        output.Write(n);
        output.Write(wave.ToArray());
      }
    }
  }

  static Graphics Surface(Bitmap b)
  {
    var g = Graphics.FromImage(b);
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    return g;
  }

  static void Text(Graphics g, string s, int x, int y, float px, Color c, bool bold = false, int width = 605, string family = "Microsoft YaHei UI")
  {
    using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
    using (var f = new Font(family, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
    using (var b = new SolidBrush(c))
    {
      if (g.MeasureString(s, f, 2000, fmt).Width > width && px > 14)
      {
        Text(g, s, x, y, px - 1, c, bold, width, family);
        return;
      }

      fmt.LineAlignment = StringAlignment.Center;
      fmt.FormatFlags |= StringFormatFlags.NoWrap;
      g.DrawString(s, f, b, new RectangleF(x, y - px * .85f, width, px * 1.7f), fmt);
    }
  }

  static void Star(Graphics g, float x, float y, float size, Color color)
  {
    using (var p = new GraphicsPath())
    using (var b = new SolidBrush(color))
    {
      float a = size * .17f;
      p.AddBezier(x, y - size, x + a, y - a, x + a, y - a, x + size, y);
      p.AddBezier(x + size, y, x + a, y + a, x + a, y + a, x, y + size);
      p.AddBezier(x, y + size, x - a, y + a, x - a, y + a, x - size, y);
      p.AddBezier(x - size, y, x - a, y - a, x - a, y - a, x, y - size);
      g.FillPath(b, p);
    }
  }

  static Bitmap Night()
  {
    var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
    var rect = new Rectangle(0, 0, W, H);
    using (var g = Surface(b))
    using (var bg = new LinearGradientBrush(rect, Color.FromArgb(28, 26, 52), Color.FromArgb(91, 71, 126), 26f))
    {
      g.FillRectangle(bg, rect);
      using (var pen = new Pen(Color.FromArgb(43, 206, 189, 244), 1.3f))
      {
        g.DrawBezier(pen, 269, 735, 736, 637, 1106, 312, 1198, -60);
        g.DrawBezier(pen, 585, 775, 892, 729, 1244, 546, 1360, 288);
        g.DrawBezier(pen, 1026, -50, 856, 61, 717, 217, 591, 463);
      }

      var rng = new Random(71);
      for (int i = 0; i < 193; i++)
      {
        int x = rng.Next(12, W - 11), y = rng.Next(12, H - 11);
        if (x < 640 && y > 120 && y < 612)
          continue;
        float d = (float)rng.NextDouble() * 2.5f + .5f;
        using (var a = new SolidBrush(Color.FromArgb(rng.Next(32, 132), 250, 238, 255)))
          g.FillEllipse(a, x, y, d, d);
      }
    }

    return b;
  }

  static readonly Dictionary<int, Bitmap> cache = new Dictionary<int, Bitmap>();
  static Bitmap Frame(Skin skin, int p)
  {
    Bitmap result;
    if (!cache.TryGetValue(p, out result))
      cache[p] = result = skin.Render(p, new Size(480, 520));
    return result;
  }

  static void Put(Graphics g, Image b, Rectangle r, float alpha)
  {
    if (alpha <= 0)
      return;
    if (alpha >= .997f)
    {
      g.DrawImage(b, r);
      return;
    }

    using (var opts = new ImageAttributes())
    {
      var m = new ColorMatrix();
      m.Matrix33 = alpha;
      opts.SetColorMatrix(m);
      g.DrawImage(b, r, 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, opts);
    }
  }

  static int Mouth(long ms)
  {
    foreach (var v in envelopes)
      if (ms >= v.start && ms < v.start + v.duration)
        return v.At(ms);
    return 0;
  }

  static void Scene(Graphics g, Skin skin, Bitmap[] beds, int k, int j)
  {
    long ms = 1000L * (begin[k] + j) / Fps;
    int t = 1000 * j / Fps;
    var pulse = (float)Math.Sin(ms * .0025);
    float fade = E((j + 1) / 10f) * E((frames[k] - j) / 10f);
    int x0 = 82 + (int)(16 * (1 - E(j / 16f)));
    for (int i = 0; i < 9; i++)
    {
      float a = (float)(.5 + .5 * Math.Sin(i * 5.1 + ms * .0021));
      Star(g, new[] { 761, 1165, 650, 705, 1024, 1106, 1215, 542, 594 }[i], new[] { 112, 246, 326, 574, 88, 588, 501, 168, 484 }[i], 3 + a * (i % 2 == 0 ? 9 : 5), Color.FromArgb(90 + (int)(137 * a), i % 3 == 0 ? Gold : Lilac));
    }

    Star(g, 91, 77, 13, Gold);
    Star(g, 104, 65, 5, Lilac);
    Text(g, "小 白", 123, 77, 27, Paper, true);
    Text(g, "桌 面 伙 伴", 215, 78, 18, Muted);
    Text(g, "0" + Math.Min(k + 1, 4) + "    /    04", 1076, 77, 19, Muted, false, 130, "Segoe UI");
    int a0 = (int)(255 * fade);
    Text(g, section[k], x0, 205, 23, Color.FromArgb(a0, Gold), true);
    Text(g, titles[k], x0 - 3, 278, 61, Color.FromArgb(a0, Paper), true, 554);
    Text(g, sub[k], x0, 363, 25, Color.FromArgb(a0, Lilac), false, 541);
    string quote = k <= 2 ? spoken[k] : k == 3 ? (t < 1820 ? "飞回我的小窝" : "今天的魔法课，研究水晶球") : t < 2370 ? "抱着尾巴睡一会儿" : t < 4500 ? "揉揉眼睛" : t < 6500 ? "伸个懒腰" : t < 8500 ? "把头发理好" : t < 10760 ? "小尾巴也要梳一梳" : "回来陪你啦";
    if (k <= 2 && t < startWords[k])
      quote = k == 0 ? "我在听…" : "";
    if (k < 3)
    {
      int amount = Mouth(ms);
      for (int i = 0; i < 5; i++)
      {
        int h = 5 + (int)((2 + amount * 1.45) * Math.Abs(Math.Sin(ms * .012 + i * 1.12)) * 2);
        using (var b = new SolidBrush(Color.FromArgb(a0, Gold)))
          g.FillRectangle(b, x0 + i * 7, 465 - h / 2, 4, h);
      }

      Text(g, quote, x0 + 53, 465, 23, Color.FromArgb(a0, Paper), false, 520);
    }
    else
    {
      Star(g, x0 + 11, 465, 11, Color.FromArgb(a0, Gold));
      Text(g, quote, x0 + 38, 465, 23, Color.FromArgb(a0, Paper));
    }

    Text(g, nav[k], x0, 600, 20, Color.FromArgb(a0, Muted));
    for (int i = 0; i < 4; i++)
    {
      int lo = begin[i], hi = i == 3 ? length : begin[i + 1];
      float percent = Dragon.Cap((begin[k] + j - lo) / (float)(hi - lo));
      using (var pen = new Pen(Color.FromArgb(66, 231, 219, 255), 3))
        g.DrawLine(pen, 83 + i * 281, 656, 348 + i * 281, 656);
      if (percent > 0)
        using (var pen = new Pen(i == Math.Min(k, 3) ? Gold : Lilac, 3))
          g.DrawLine(pen, 83 + i * 281, 656, 83 + i * 281 + 265 * percent, 656);
    }

    if (k < 3)
    {
      int pose = k == 0 ? (t < 1320 ? 181 : 180) : k == 1 ? (t < lastWord[1] * .52 ? 178 : 179) : (t < lastWord[2] * .5 ? 184 : 181);
      var frame = new ExpressionFrame
      {
        pose = pose,
        open = Mouth(ms),
        elapsed = t,
        hearing = pose == 181,
        voice = t >= startWords[k] && t <= lastWord[k]
      };
      float shift = (float)(1 - E(j / 15f));
      using (var face = Skin.Animate(Frame(skin, pose), frame))
      {
        Put(g, face, new Rectangle(678 + (int)(shift * 15), 56 + (int)(pulse * 2), 504, 546), fade);
      }
    }
    else
    {
      var box = new Rectangle(630, 345, 590, 298);
      var spot = NestArt.Guest(box, new Size(330, 358));
      var state = new ExpressionFrame();
      bool tuck = true;
      int pose;
      if (k == 3)
      {
        if (t < 1690)
        {
          float phase = E(t / 1690.0);
          tuck = false;
          spot.Offset((int)(-165 * (1 - phase)), (int)(-103 * (1 - phase) - 64 * Math.Sin(Math.PI * phase)));
          pose = 156 + (t / 144) % 4;
        }
        else
        {
          pose = Performance.Orb;
          state = new ExpressionFrame
          {
            pose = pose,
            elapsed = t - 1690
          };
        }
      }
      else
      {
        var tr = new NestTrip
        {
          since = 2370,
          place = VisitPlace.Nap,
          step = t < 2370 ? VisitStep.Settled : VisitStep.Waking
        };
        string title;
        pose = tr.Pose(t, 1, out title, ref state);
        if (t >= 10740)
        {
          tuck = false;
          pose = 156 + (t / 144) % 4;
          float phase = E((t - 10740) / 1060f);
          spot.Offset((int)(142 * phase), (int)(-162 * phase));
        }
      }

      Put(g, beds[k == 3 && t >= 1690 ? 1 : 0], box, fade);
      var still = Frame(skin, pose);
      using (var animated = state.pose == 0 ? null : Skin.Animate(still, state))
      using (var guest = new Bitmap(spot.Width, spot.Height, PixelFormat.Format32bppPArgb))
      {
        using (var layer = Surface(guest))
          layer.DrawImage(animated ?? still, new Rectangle(Point.Empty, spot.Size));
        using (var rest = tuck ? NestArt.Tuck(guest, spot, box) : null)
          Put(g, rest ?? guest, spot, fade);
      }
    }
  }

  static int Main(string[] args)
  {
    string dir = args[0], root = args[1];
    bool movie = args.Length >= 3;
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Sound(dir, root);
    var data = new byte[W * H * 4];
    using (var art = new NestArt())
    using (var skin = new Skin())
    using (var canvas = new Bitmap(W, H, PixelFormat.Format32bppPArgb))
    using (var bg = Night())
    using (var ff = new Process())
    {
      var beds = new[]
      {
        art.Render(new Size(590, 298), 15),
        art.Render(new Size(590, 298), 7)
      };
      if (movie)
      {
        ff.StartInfo = new ProcessStartInfo(args[2], "-v error -y -f rawvideo -pixel_format bgra -video_size 1280x720 -framerate 30 -i pipe:0 -i \"" + Path.Combine(dir, "showcase.wav") + "\" -c:v libx264 -crf 16 -preset veryfast -threads 3 -pix_fmt yuv420p -c:a aac -b:a 96k -movflags +faststart \"" + Path.Combine(dir, "showcase.mp4") + "\"")
        {
          UseShellExecute = false,
          CreateNoWindow = true,
          RedirectStandardInput = true,
          WindowStyle = ProcessWindowStyle.Hidden
        };
        ff.Start();
      }

      for (int k = 0; k < 5; k++)
      {
        for (int j = 0; j < frames[k]; j++)
        {
          int snap = new[]
          {
            66,
            47,
            63,
            122,
            118
          }[k];
          if (!movie && j != snap)
            continue;
          using (var g = Surface(canvas))
          {
            g.DrawImageUnscaled(bg, 0, 0);
            Scene(g, skin, beds, k, j);
          }

          if (j == snap)
            canvas.Save(Path.Combine(dir, "example-" + k + ".png"), ImageFormat.Png);
          if (movie)
          {
            var b = canvas.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
              Marshal.Copy(b.Scan0, data, 0, data.Length);
            }
            finally
            {
              canvas.UnlockBits(b);
            }

            ff.StandardInput.BaseStream.Write(data, 0, data.Length);
          }
        }

        Console.WriteLine("Scene " + k + " frames " + frames[k]);
      }

      foreach (var b in cache.Values)
        b.Dispose();
      foreach (var b in beds)
        b.Dispose();
      if (movie)
      {
        ff.StandardInput.Close();
        ff.WaitForExit();
        return ff.ExitCode;
      }

      return 0;
    }
  }
}
