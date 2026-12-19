using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Reflection;
using System.IO;

sealed partial class Skin
{
  readonly Stream expressionsFile = Assembly.GetExecutingAssembly().GetManifestResourceStream("expressions");
  readonly Stream approvedFile = Assembly.GetExecutingAssembly().GetManifestResourceStream("approved");
  Bitmap expressionAtlas, standing;
  sealed class Joint
  {
    internal PointF pivot;
    internal PointF[] clip;
    internal float limit, offset;
  }

  sealed class Layout
  {
    internal readonly Rectangle source;
    internal readonly RectangleF dest;
    internal readonly PointF mouth;
    internal readonly int slope;
    internal readonly List<Joint> pieces = new List<Joint>();
    readonly float zoom;
    internal Layout(int x, int y, int w, int h, int mx, int my, int angle = 0, int height = 170)
    {
      source = new Rectangle(x, y, w, h);
      zoom = height / (float)h;
      slope = angle;
      dest = new RectangleF(96 - w * zoom * .5f, 200 - height, w * zoom, height);
      mouth = At(mx, my);
    }

    internal PointF At(float x, float y)
    {
      return new PointF(dest.X + (x - source.X) * zoom, dest.Y + (y - source.Y) * zoom);
    }

    internal Layout Limb(float strength, float lag, int a, int b, params int[] points)
    {
      var shape = new PointF[points.Length / 2];
      for (int i = 0; i < shape.Length; i++)
        shape[i] = At(points[2 * i], points[i * 2 + 1]);
      pieces.Add(new Joint { pivot = At(a, b), clip = shape, limit = strength, offset = lag });
      return this;
    }
  }

  // Sprite-space anchors for separate, rigid appendages. Each contour ends
  // at its own hinge. The body, horns, clothes and face remain undeformed.
  static readonly Layout[] maps =
  {
    new Layout(92, 3, 378, 484, 284, 203).Limb(4.7f, 0, 180, 237, 96, 217, 154, 213, 184, 211, 178, 249, 160, 277, 140, 286, 95, 282).Limb(-4.7f, .04f, 379, 237, 374, 211, 411, 213, 462, 215, 464, 275, 414, 285, 396, 266).Limb(2.5f, .8f, 366, 417, 379, 344, 419, 351, 436, 410, 411, 468, 338, 478, 317, 470, 363, 442, 375, 416, 386, 404),
    new Layout(607, 2, 329, 485, 769, 217).Limb(4, .10f, 687, 275, 683, 243, 699, 243, 688, 280, 672, 310, 650, 325, 612, 333, 614, 283).Limb(-4, 0, 859, 277, 848, 240, 858, 236, 913, 255, 929, 316, 922, 329, 883, 314, 865, 302).Limb(2, .8f, 864, 416, 868, 342, 916, 367, 919, 448, 863, 474, 813, 470, 849, 450, 861, 423),
    new Layout(1096, 0, 356, 490, 1267, 199, -15).Limb(4.4f, .1f, 1177, 276, 1184, 238, 1200, 242, 1181, 291, 1160, 326, 1103, 334, 1114, 275).Limb(-4.4f, 0, 1372, 278, 1358, 239, 1380, 242, 1433, 273, 1445, 333, 1396, 315, 1378, 295).Limb(2.7f, .6f, 1378, 415, 1374, 347, 1429, 358, 1431, 448, 1370, 475, 1317, 471, 1363, 435),
    new Layout(109, 505, 373, 491, 256, 713, -9).Limb(3.8f, .2f, 197, 794, 189, 756, 213, 762, 185, 821, 159, 853, 132, 846, 124, 770).Limb(-3.8f, .1f, 391, 758, 378, 731, 402, 725, 478, 735, 476, 806, 439, 789, 414, 802, 395, 783).Limb(3, .7f, 404, 904, 404, 839, 467, 824, 478, 899, 439, 968, 377, 974, 348, 960, 398, 938),
    new Layout(583, 505, 374, 491, 772, 736, 0, 153).Limb(3.6f, 0, 663, 798, 653, 763, 684, 753, 665, 795, 649, 827, 612, 848, 591, 836, 592, 785).Limb(-3.6f, .1f, 877, 797, 855, 752, 878, 759, 940, 785, 951, 851, 908, 831, 890, 818),
    new Layout(1092, 505, 357, 491, 1268, 708, -9).Limb(3.6f, 0, 1174, 791, 1163, 753, 1181, 741, 1175, 794, 1154, 827, 1098, 839, 1096, 769).Limb(-3.6f, .1f, 1361, 794, 1356, 760, 1375, 742, 1433, 771, 1446, 839, 1395, 829, 1384, 800),
    new Layout(132, 0, 896, 1306, 581, 548).Limb(4, 0, 298, 726, 334, 647, 314, 709, 312, 797, 289, 839, 264, 846, 196, 848, 139, 863, 139, 735).Limb(-4, .08f, 863, 726, 832, 647, 869, 696, 918, 680, 1026, 762, 1026, 864, 970, 835, 891, 838, 865, 799).Limb(2.8f, .77f, 874, 1053, 884, 879, 991, 888, 1022, 1020, 982, 1170, 873, 1267, 730, 1271, 787, 1198, 838, 1149, 875, 1087).Limb(3.4f, .3f, 337, 497, 275, 491, 324, 459, 343, 468, 344, 510, 343, 524, 288, 527)
  };
  void DrawExpression(Graphics g, int index)
  {
    int k = index - Performance.Joy;
    Layout m = maps[k];
    if (k == 6)
    {
      if (standing == null)
        standing = new Bitmap(approvedFile);
      g.DrawImage(standing, m.dest, m.source, GraphicsUnit.Pixel);
    }
    else
    {
      if (expressionAtlas == null)
        expressionAtlas = new Bitmap(expressionsFile);
      g.DrawImage(expressionAtlas, m.dest, m.source, GraphicsUnit.Pixel);
    }
  }

  void DisposeExpressions()
  {
    if (standing != null)
      standing.Dispose();
    if (expressionAtlas != null)
      expressionAtlas.Dispose();
    approvedFile.Dispose();
    expressionsFile.Dispose();
  }

  static void Mouth(Graphics g, Layout layout, int opening)
  {
    if (opening < 1)
      return;
    var saved = g.Save();
    g.TranslateTransform(layout.mouth.X, layout.mouth.Y - .58f);
    g.RotateTransform(layout.slope);
    float amount = Math.Min(7, opening) / 7f;
    float w = 2.98f + .72f * amount, h = 1.1f + 4.7f * amount;
    using (var p = new GraphicsPath())
    {
      p.AddBezier(-w, -.43f, -w * .52f, -1 - w * .19f, w * .5f, -1 - w * .19f, w, -.43f);
      p.AddBezier(w, -.43f, w * .67f, h, -w * .69f, h, -w, -.43f);
      p.CloseFigure();
      using (var fill = new LinearGradientBrush(new PointF(0, -1.8f), new PointF(0, h), Color.FromArgb(85, 30, 63), Color.FromArgb(226, 101, 122)))
        g.FillPath(fill, p);
      if (opening > 2)
      {
        var part = g.Save();
        g.SetClip(p, CombineMode.Intersect);
        using (var tongue = new SolidBrush(Color.FromArgb(255, 157, 160)))
          g.FillEllipse(tongue, -w * .83f, h * .29f, w * 1.68f, h * .86f);
        g.Restore(part);
      }

      using (var edge = new Pen(Color.FromArgb(121, 52, 76), .66f))
        g.DrawPath(edge, p);
    }

    g.Restore(saved);
  }

  static void Flare(Graphics g, PointF p, float r, int a)
  {
    using (var ink = new SolidBrush(Color.FromArgb(a, 255, 249, 221)))
    {
      var corners = new PointF[8];
      for (int i = 0; i < 8; i++)
      {
        double phi = i * Math.PI / 4;
        float d = (i % 2 == 0 ? 1 : .28f) * r;
        corners[i] = new PointF(p.X + (float)Math.Cos(phi) * d * .78f, p.Y + (float)Math.Sin(phi) * d);
      }

      g.FillPolygon(ink, corners);
    }
  }

  static internal Bitmap Animate(Bitmap rest, ExpressionFrame f)
  {
    if (f.pose < 178 || f.pose > 184)
      return (Bitmap)rest.Clone();
    Layout m = maps[f.pose - 178];
    var b = new Bitmap(rest.Width, rest.Height, PixelFormat.Format32bppPArgb);
    float sec = f.elapsed * .001f;
    float pulse = (float)Math.Sin(sec * 3.7);
    using (var g = Graphics.FromImage(b))
    {
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.ScaleTransform(b.Width / 192f, b.Height / 208f);
      float nod = .63f * pulse + (f.hearing ? 1.25f * (float)Math.Sin(sec * 2.1) : 0) + f.open * .12f;
      g.TranslateTransform(0, nod);
      var whole = g.Save();
      foreach (var limb in m.pieces)
        using (var path = new GraphicsPath())
        {
          path.AddPolygon(limb.clip);
          g.SetClip(path, CombineMode.Exclude);
        }

      var target = new RectangleF(0, 0, 192, 208);
      g.DrawImage(rest, target);
      g.Restore(whole);
      foreach (var joint in m.pieces)
      {
        var state = g.Save();
        float t = sec * (joint.offset > .5 ? 2.78f : 3.35f) - joint.offset;
        float angle = joint.limit * (.8f * (float)Math.Sin(t) + .2f * (float)Math.Sin(2 * t) + f.open * .026f);
        g.TranslateTransform(joint.pivot.X, joint.pivot.Y);
        g.RotateTransform(angle);
        g.TranslateTransform(-joint.pivot.X, -joint.pivot.Y);
        using (var mask = new GraphicsPath())
        {
          mask.AddPolygon(joint.clip);
          using (var line = new Pen(Color.Black, 1.7f))
          using (var extra = (GraphicsPath)mask.Clone())
          {
            extra.Widen(line);
            g.SetClip(mask);
            g.SetClip(extra, CombineMode.Union);
          }

          g.DrawImage(rest, target);
        }

        g.Restore(state);
      }

      Mouth(g, m, f.open);
      if (f.pose == Performance.Orb)
      {
        PointF center = m.At(772, 813);
        using (var glow = new SolidBrush(Color.FromArgb((int)(51 + 24 * pulse), 248, 212, 255)))
          g.FillEllipse(glow, center.X - 11, center.Y - 11, 22, 22);
        for (int i = 0; i < 3; i++)
        {
          double a = sec * 1.8 + i * 2.094;
          Flare(g, new PointF(center.X + (float)Math.Cos(a) * 9, center.Y + (float)Math.Sin(a) * 6), 1.8f + .8f * (float)Math.Cos(a), 230);
        }
      }

      if (f.pose == Performance.Joy)
      {
        Flare(g, m.At(139, 110), 3.3f + pulse, 234);
        Flare(g, m.At(421, 138), 3.1f - pulse, 228);
      }
    }

    return b;
  }
}
