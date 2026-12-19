using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;

sealed partial class Skin
{
  sealed class Strip : IDisposable
  {
    readonly Stream source;
    internal readonly Bitmap image;
    readonly Rectangle[] rectangles;
    internal Strip(string name, Rectangle[] rects)
    {
      source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
      image = new Bitmap(source);
      rectangles = rects;
    }

    internal void Paint(Graphics g, int frame, float h, float baseline, float dx = 0)
    {
      var r = rectangles[frame];
      r.Inflate(2, 2);
      float scale = Math.Min(188f / r.Width, h / r.Height);
      float width = r.Width * scale, height = r.Height * scale;
      g.DrawImage(image, new RectangleF(96 - width * .5f + dx, baseline - height, width, height), r, GraphicsUnit.Pixel);
    }

    public void Dispose()
    {
      image.Dispose();
      source.Dispose();
    }
  }

  readonly Strip daily = new Strip("daily", new[] { new Rectangle(90, 11, 215, 327), new Rectangle(439, 12, 219, 326), new Rectangle(786, 12, 225, 326), new Rectangle(1140, 12, 223, 326), new Rectangle(92, 376, 219, 324), new Rectangle(445, 373, 219, 327), new Rectangle(796, 372, 225, 328), new Rectangle(1148, 375, 221, 325), new Rectangle(94, 736, 213, 326), new Rectangle(444, 736, 217, 326), new Rectangle(796, 737, 216, 325), new Rectangle(1151, 737, 212, 325) });
  readonly Strip mood = new Strip("mood", new[] { new Rectangle(76, 10, 261, 325), new Rectangle(433, 10, 244, 325), new Rectangle(786, 10, 231, 325), new Rectangle(1141, 10, 227, 325), new Rectangle(81, 371, 229, 324), new Rectangle(434, 370, 230, 325), new Rectangle(778, 371, 237, 324), new Rectangle(1134, 368, 252, 327), new Rectangle(79, 730, 230, 327), new Rectangle(412, 729, 264, 329), new Rectangle(772, 732, 252, 325), new Rectangle(1136, 730, 236, 327) });
  readonly Strip sky = new Strip("sky", new[] { new Rectangle(76, 13, 227, 334), new Rectangle(439, 13, 225, 334), new Rectangle(801, 13, 226, 334), new Rectangle(1164, 13, 225, 334), new Rectangle(65, 370, 235, 337), new Rectangle(397, 370, 286, 337), new Rectangle(743, 370, 325, 337), new Rectangle(1140, 370, 254, 337), new Rectangle(32, 736, 256, 329), new Rectangle(412, 732, 249, 331), new Rectangle(794, 733, 268, 331), new Rectangle(1163, 733, 217, 335) });
  readonly Strip ascend = new Strip("ascend", new[] { new Rectangle(28, 12, 341, 633), new Rectangle(402, 11, 340, 634), new Rectangle(777, 11, 340, 634), new Rectangle(20, 697, 362, 634), new Rectangle(382, 697, 382, 634), new Rectangle(783, 698, 338, 633) });
  void PaintDaily(Graphics g, int n)
  {
    if (n >= 164 && n < 170)
    {
      ascend.Paint(g, n - 164, 196, 202, n == 164 || n == 167 ? -5 : 0);
    }
    else if (n >= 170 && n < 178)
    {
      mood.Paint(g, 8, 170, 200);
      for (int i = 0; i < 2; i++)
      {
        float x = i == 0 ? 86 : 110, y = 92;
        var pts = new PointF[56];
        for (int k = 0; k < pts.Length; k++)
        {
          double a = k * .26 + (n - 170) * Math.PI * .25;
          pts[k] = new PointF(x + .114f * k * (float)Math.Cos(a), y + .114f * k * (float)Math.Sin(a));
        }

        using (var pen = new Pen(Color.FromArgb(95, 61, 143), 1.48f))
          g.DrawLines(pen, pts);
      }
    }
    else if (n >= 152)
    {
      sky.Paint(g, n - 152, n < 156 ? 161 : 170, n < 156 ? 199 : 200, n == 160 ? 9 : n == 162 ? -7 : 0);
    }
    else if (n >= 140)
    {
      int frame = n - 140;
      mood.Paint(g, frame, 170, 200, frame == 0 ? -3 : frame == 1 ? 5 : frame == 2 ? -4 : frame == 6 ? -5 : 0);
    }
    else
      daily.Paint(g, n - 128, 170, 200);
  }

  void DisposeDaily()
  {
    daily.Dispose();
    mood.Dispose();
    sky.Dispose();
    ascend.Dispose();
    wardrobe.Dispose();
  }
}
