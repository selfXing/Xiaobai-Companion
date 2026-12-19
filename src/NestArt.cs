using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal sealed class NestArt : IDisposable
{
  internal static readonly int[] prices =
  {
    12,
    20,
    26,
    36
  };
  internal static readonly string[] items =
  {
    "星星抱枕",
    "月牙灯",
    "玩偶兔",
    "星云水晶球"
  };
  static readonly Rectangle[] source =
  {
    new Rectangle(28, 650, 366, 353),
    new Rectangle(437, 610, 293, 400),
    new Rectangle(808, 601, 309, 418),
    new Rectangle(1176, 638, 318, 368),
    new Rectangle(77, 6, 1382, 587)
  };
  static readonly Rectangle[] dest =
  {
    new Rectangle(350, 286, 330, 318),
    new Rectangle(34, 23, 284, 388),
    new Rectangle(1004, 189, 283, 384),
    new Rectangle(1302, 414, 274, 317),
    new Rectangle(106, 210, 1382, 587)
  };
  readonly Stream file;
  readonly Bitmap sheet;
  internal NestArt()
  {
    file = Assembly.GetExecutingAssembly().GetManifestResourceStream("nest");
    sheet = new Bitmap(file);
  }

  internal static Size SizeFor(int actor)
  {
    int w = Math.Max(145, Math.Min(560, (int)Math.Round(actor * 1.79)));
    return new Size(w, (int)Math.Round(w * .505));
  }

  // The crest of the embroidered front bolster. Both the furniture and
  // visiting dragon are tucked behind the same curve, in design coordinates.
  static GraphicsPath Front()
  {
    var p = new GraphicsPath();
    p.StartFigure();
    p.AddLine(0, 370, 195, 420);
    p.AddBezier(195, 420, 235, 461, 328, 477, 385, 490);
    p.AddBezier(385, 490, 436, 492, 502, 512, 520, 567);
    p.AddBezier(520, 567, 555, 532, 626, 530, 660, 583);
    p.AddBezier(660, 583, 705, 570, 769, 578, 794, 605);
    p.AddBezier(794, 605, 839, 568, 904, 575, 932, 583);
    p.AddBezier(932, 583, 966, 535, 1042, 525, 1072, 566);
    p.AddBezier(1072, 566, 1101, 495, 1167, 492, 1212, 491);
    p.AddBezier(1212, 491, 1290, 477, 1386, 438, 1426, 414);
    p.AddLine(1426, 414, 1600, 370);
    p.AddLine(1600, 370, 1600, 808);
    p.AddLine(1600, 808, 0, 808);
    p.CloseFigure();
    return p;
  }

  void Part(Graphics g, int index, Rectangle target)
  {
    // Treat the tiny residual alpha of a painted matte as zero. This also
    // leaves the transparent part of the layered window click-through.
    using (var options = new ImageAttributes())
    {
      var matrix = new ColorMatrix();
      matrix.Matrix33 = 1.075f;
      matrix.Matrix43 = -.062f;
      options.SetColorMatrix(matrix);
      options.SetWrapMode(WrapMode.TileFlipXY);
      var s = source[index];
      g.DrawImage(sheet, target, s.X, s.Y, s.Width, s.Height, GraphicsUnit.Pixel, options);
    }
  }

  internal void Preview(Graphics g, int i, Rectangle area)
  {
    var s = source[i];
    float k = Math.Min(area.Width / (float)s.Width, area.Height / (float)s.Height);
    var box = new Rectangle(0, 0, (int)(s.Width * k), (int)(s.Height * k));
    box.Offset(area.X + (area.Width - box.Width) / 2, area.Y + (area.Height - box.Height) / 2);
    Part(g, i, box);
  }

  internal Bitmap Render(Size size, int bits)
  {
    var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
    using (var g = Graphics.FromImage(b))
    {
      g.Clear(Color.Transparent);
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.ScaleTransform(size.Width / 1600f, size.Height / 808f);
      if ((bits & 2) != 0)
        Part(g, 1, dest[1]);
      Part(g, 4, dest[4]);
      var state = g.Save();
      using (var clip = Front())
        g.SetClip(clip, CombineMode.Exclude);
      if ((bits & 1) != 0)
        Part(g, 0, dest[0]);
      if ((bits & 4) != 0)
        Part(g, 2, dest[2]);
      g.Restore(state);
      if ((bits & 8) != 0)
        Part(g, 3, dest[3]);
    }

    return b;
  }

  internal static Rectangle Guest(Rectangle home, Size actor)
  {
    return new Rectangle(home.X + (home.Width - actor.Width) / 2, home.Y + (int)(home.Height * .81) - actor.Height, actor.Width, actor.Height);
  }

  internal static Bitmap Tuck(Bitmap original, Rectangle actor, Rectangle home)
  {
    var b = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppPArgb);
    using (var g = Graphics.FromImage(b))
    using (var path = Front())
    using (var map = new Matrix(home.Width / 1600f, 0, 0, home.Height / 808f, home.Left - actor.Left, home.Top - actor.Top))
    {
      path.Transform(map);
      g.SetClip(path, CombineMode.Exclude);
      g.DrawImageUnscaled(original, 0, 0);
    }

    return b;
  }

  public void Dispose()
  {
    sheet.Dispose();
    file.Dispose();
  }
}

sealed partial class Gaze
{
  internal sealed class MoonHome : PassiveSurface
  {
    readonly NestArt art;
    readonly Profile save;
    internal readonly Action<bool> touch;
    internal Rectangle scene { get; private set; }

    Point press;
    Rectangle origin;
    int lastBits = -1;
    bool grabbed, moved;
    internal bool Held
    {
      get
      {
        return grabbed;
      }
    }

    internal MoonHome(Profile p, NestArt a, Action<bool> tap)
    {
      save = p;
      art = a;
      touch = tap;
      AutoScaleMode = AutoScaleMode.None;
      FormBorderStyle = FormBorderStyle.None;
      Text = "小白 · 月光小窝";
      StartPosition = FormStartPosition.Manual;
      Cursor = Cursors.Hand;
    }

    protected override CreateParams CreateParams
    {
      get
      {
        var cp = base.CreateParams;
        cp.ExStyle |= 0x80000;
        return cp;
      }
    }

    internal static Rectangle ClampBed(Rectangle box, Rectangle area)
    {
      int spare = Math.Min(Math.Max(0, area.Height - box.Height), (int)(box.Height * .48));
      return Bound(box, new Rectangle(area.Left, area.Top + spare, area.Width, area.Height - spare));
    }

    internal Rectangle Position(Rectangle pet, bool reset)
    {
      Size size = NestArt.SizeFor(pet.Width);
      var area = Screen.FromRectangle(pet).WorkingArea;
      int margin = Math.Max(5, pet.Width / 16);
      int x = pet.Left - size.Width - margin;
      if (x < area.Left)
        x = pet.Right + margin;
      var next = new Rectangle(x, Math.Min(area.Bottom - margin, pet.Bottom) - size.Height, size.Width, size.Height);
      if (!reset && save.Yes("placed", false))
      {
        next.Location = new Point(save.Num("bedX", x, -200000, 200000), save.Num("bedY", next.Y, -200000, 200000));
        area = Screen.FromRectangle(next).WorkingArea;
      }

      return ClampBed(next, area);
    }

    internal void Remember()
    {
      if (scene.IsEmpty)
        return;
      save.Set("bedX", scene.Left);
      save.Set("bedY", scene.Top);
      save.Set("placed", true);
      save.Flush(true);
    }

    internal void Present(Rectangle target, int items, IntPtr actor)
    {
      if (grabbed)
        return;
      if (Visible && scene == target && items == lastBits)
        return;
      bool repaint = !Visible || scene.Size != target.Size || items != lastBits;
      if (!Visible)
      {
        Bounds = target;
        Show();
      }

      if (repaint)
      {
        using (var picture = art.Render(target.Size, items))
        {
          var bm = picture.GetHbitmap(Color.FromArgb(0));
          var dc = CreateCompatibleDC(IntPtr.Zero);
          var old = SelectObject(dc, bm);
          try
          {
            Point orig = Point.Empty, at = target.Location;
            Size size = target.Size;
            var blend = new Blend
            {
              alpha = 255,
              format = 1
            };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, dc, ref orig, 0, ref blend, 2))
            {
              Hide();
              return;
            }
          }
          finally
          {
            SelectObject(dc, old);
            DeleteDC(dc);
            DeleteObject(bm);
          }
        }
      }

      scene = target;
      lastBits = items;
      SetWindowPos(Handle, actor == IntPtr.Zero ? (IntPtr)(-1) : actor, target.X, target.Y, 0, 0, 0x211);
    }

    internal void Stow()
    {
      grabbed = moved = false;
      if (Capture)
        Capture = false;
      if (Visible)
        Hide();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
      base.OnMouseDown(e);
      if (e.Button != MouseButtons.Left || grabbed)
        return;
      press = new Point(scene.X + e.X, scene.Y + e.Y);
      origin = scene;
      moved = false;
      Capture = true;
      grabbed = Capture;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
      base.OnMouseMove(e);
      if (!grabbed || !Capture)
        return;
      Point current = new Point(scene.X + e.X, scene.Y + e.Y);
      if (!moved && !Beyond(current, press, Math.Max(4, scene.Width / 45)))
        return;
      moved = true;
      var next = origin;
      next.Offset(current.X - press.X, current.Y - press.Y);
      scene = ClampBed(next, Screen.FromPoint(current).WorkingArea);
      SetWindowPos(Handle, IntPtr.Zero, scene.X, scene.Y, 0, 0, 0x215);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
      base.OnMouseUp(e);
      if (e.Button == MouseButtons.Right && !grabbed)
      {
        touch(true);
        return;
      }

      if (e.Button != MouseButtons.Left || !grabbed)
        return;
      bool dragged = moved;
      grabbed = moved = false;
      Capture = false;
      if (dragged)
        Remember();
      else
        touch(false);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
      base.OnMouseCaptureChanged(e);
      if (!Capture && grabbed)
      {
        if (moved)
          Remember();
        grabbed = moved = false;
      }
    }
  }
}
