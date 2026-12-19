using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;

class FaceCheck
{
  static int n;
  static void OK(bool value, string s)
  {
    if (!value)
      throw new Exception(s);
    Console.WriteLine("PASS " + s);
    n++;
  }

  static void Contact(Skin skin, string dir, int size)
  {
    int h = (int)(size * 208.0 / 192);
    using (var image = new Bitmap(4 * size, 2 * h))
    using (var g = Graphics.FromImage(image))
    {
      g.Clear(Color.FromArgb(66, 64, 87));
      for (int i = 0; i < 8; i++)
      {
        int p = i % 7 + 178;
        var frame = new ExpressionFrame
        {
          pose = p,
          open = i == 7 ? 0 : 7,
          voice = true,
          elapsed = 440
        };
        using (var b = skin.Render(p, new Size(size, h)))
        using (var posed = Skin.Animate(b, frame))
        {
          g.DrawImageUnscaled(posed, (i % 4) * size, i / 4 * h);
        }
      }

      image.Save(Path.Combine(dir, "express-check.png"));
    }
  }

  [STAThread]
  static int Main(string[] args)
  {
    try
    {
      Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
      using (var skin = new Skin())
      {
        Contact(skin, args[0], 312);
        var tick = Stopwatch.StartNew();
        for (int k = 0; k < 28; k++)
        {
          skin.outfit = k / 7;
          skin.ornament = k / 7;
          int p = k % 7 + 178;
          using (var b = skin.Render(p, new Size(192, 208)))
            for (int i = 0; i < 17; i++)
            {
              using (var live = Skin.Animate(b, new ExpressionFrame { pose = p, elapsed = i * 63, open = i % 8 }))
              {
                if (live.GetPixel(0, 0).A != 0 || live.GetPixel(96, 90).A < 64)
                  throw new Exception("bad frame " + p);
              }
            }
        }

        Console.WriteLine("476 frames / " + tick.ElapsedMilliseconds + " ms");
      }

      var act = new Performance();
      act.Hear(true, 1);
      OK(act.At(10).hearing && act.At(10).pose == 181, "listener");
      act.Hear(false, 66);
      act.React("你好", "哈哈，我成功了！", 129);
      OK(act.At(220).pose == 178 && act.At(220).open == 0, "joy");
      OK(Performance.Match("小白好可爱", "谢谢") == 179 && Performance.Match("为什么", "不清楚") == 180, "shy + puzzled");
      using (var engine = new VoiceLink(args[1]))
      {
        int samples = 0, open = 0, quiet = 0, levels = 0;
        engine.pulse = act.Cue;
        engine.RenderForCheck("早上好，我是小白！今天也一起加油吧！", 2, pcm =>
        {
          long now = Companion.time.ElapsedMilliseconds;
          for (int i = 0; i < (pcm.Length - 44) / 48; i += 40)
          {
            var f = act.At(now + i);
            samples++;
            if (f.open > 0)
              open++;
            else
              quiet++;
            levels |= 1 << f.open;
          }
        });
        Console.WriteLine("PCM samples=" + samples + " open=" + open + " quiet=" + quiet + " flags=" + levels);
        OK(open > 20 && quiet >= 4 && levels >= 31 && act.At(Companion.time.ElapsedMilliseconds).open == 0, "offline PCM response and release");
      }

      act.Cue(new byte[5000], 750);
      OK(act.At(781).open == 0, "silence");
      OK(act.At(8100).pose == 0, "back to normal");
      Console.WriteLine("ALL " + n);
      return 0;
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex);
      return 1;
    }
  }
}
