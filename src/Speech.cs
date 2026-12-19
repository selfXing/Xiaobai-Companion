using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal sealed class Speech : PassiveSurface
{
  [StructLayout(LayoutKind.Sequential, Pack = 1)]
  struct Blend
  {
    public byte op, flags, alpha, format;
  }

  [DllImport("user32.dll")]
  static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, ref Point dest, ref Size sz, IntPtr src, ref Point o, uint key, ref Blend b, int flags);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")]
  static extern bool DeleteObject(IntPtr o);
  protected override CreateParams CreateParams
  {
    get
    {
      var cp = base.CreateParams;
      cp.ExStyle |= 0x80020;
      return cp;
    }
  }

  const int Pad = 7, Body = 30, Tip = 8;
  const int CloseSpan = 22;
  readonly CloseButton close;
  internal event Action Dismissed;
  // Keep the message itself click-through. Only the small circular button
  // owns a mouse target, so clicking through the text still reaches the app.
  internal static Rectangle ButtonBox(Size size, int dpi, bool side, bool right)
  {
    float s = dpi / 96f;
    int diameter = (int)Math.Round(CloseSpan * s);
    int x = size.Width - (int)Math.Round((Pad + 2 + (side && !right ? Tip : 0)) * s) - diameter;
    int y = (int)Math.Round((Pad + 4 + (side ? Tip / 2 : 0)) * s);
    return new Rectangle(x, y, diameter, diameter);
  }

  static void PaintClose(Graphics g, Rectangle bounds, bool hot, bool pressed)
  {
    float scale = bounds.Width / (float)CloseSpan;
    float cx = bounds.X + bounds.Width * .5f, cy = bounds.Y + bounds.Height * .5f;
    float rad = (hot ? 9.3f : 8.45f) * scale, d = 3.15f * scale;
    Color fill = pressed ? Color.FromArgb(129, 93, 180) : hot ? Color.FromArgb(228, 215, 249) : Color.FromArgb(243, 237, 252);
    Color mark = pressed ? Color.White : hot ? Color.FromArgb(80, 49, 132) : Color.FromArgb(116, 86, 157);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    using (var b = new SolidBrush(fill))
      g.FillEllipse(b, cx - rad, cy - rad, rad * 2, rad * 2);
    using (var p = new Pen(mark, scale * 1.4f))
    {
      p.StartCap = p.EndCap = LineCap.Round;
      g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
      g.DrawLine(p, cx - d, cy + d, cx + d, cy - d);
    }
  }

  sealed class CloseButton : PassiveSurface
  {
    readonly Action clicked;
    bool hot, armed;
    internal bool Held
    {
      get
      {
        return armed;
      }
    }

    internal CloseButton(Action callback)
    {
      clicked = callback;
      Text = "小白 · 收起气泡";
      AccessibleName = "收起本次工作气泡";
      AccessibleRole = AccessibleRole.PushButton;
      AccessibleDescription = "下次任务开始时自动恢复。";
      FormBorderStyle = FormBorderStyle.None;
      AutoScaleMode = AutoScaleMode.None;
      StartPosition = FormStartPosition.Manual;
      BackColor = Color.FromArgb(255, 253, 255);
      Cursor = Cursors.Hand;
      DoubleBuffered = true;
    }

    internal void Place(Speech parent, Rectangle pos)
    {
      if (Bounds != pos)
      {
        CancelPress();
        bool resize = Size != pos.Size;
        Bounds = pos;
        if (resize || Region == null)
        {
          using (var path = new GraphicsPath())
          {
            path.AddEllipse(ClientRectangle);
            var old = Region;
            Region = new Region(path);
            if (old != null)
              old.Dispose();
          }
        }
      }

      if (!Visible)
      {
        Show(parent);
        Update();
      }
    }

    internal void Remove()
    {
      CancelPress();
      if (Visible)
        Hide();
    }

    void CancelPress()
    {
      armed = false;
      hot = false;
      if (IsHandleCreated && Capture)
        Capture = false;
    }

    void Hover(bool value)
    {
      if (hot != value)
      {
        hot = value;
        Invalidate();
      }
    }

    bool ContainsPoint(Point p)
    {
      return ClientRectangle.Contains(p) && (Region == null || Region.IsVisible(p));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
      base.OnMouseEnter(e);
      Hover(true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
      base.OnMouseLeave(e);
      Hover(false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
      base.OnMouseMove(e);
      Hover(ContainsPoint(e.Location));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
      PaintClose(e.Graphics, ClientRectangle, hot, hot && armed);
    }

    protected override void WndProc(ref Message m)
    {
      int code = m.Msg;
      if (code == 0x21)
      {
        m.Result = (IntPtr)3;
        return;
      } // MA_NOACTIVATE

      if (code == 0x215 || code == 0x1f)
      {
        if (armed)
        {
          CancelPress();
          Invalidate();
        }
      }

      if (code == 0x201 || code == 0x203 || code == 0x202)
      {
        int v = unchecked((int)m.LParam.ToInt64());
        bool inside = Visible && ContainsPoint(new Point((short)v, (short)(v >> 16)));
        if (code != 0x202)
        {
          if (inside)
          {
            Capture = true;
            armed = Capture;
            hot = true;
            Invalidate();
          }
        }
        else
        {
          bool accept = armed && Capture && inside;
          CancelPress();
          Invalidate();
          if (accept)
            clicked();
        }

        m.Result = IntPtr.Zero;
        return;
      }

      if (code >= 0x204 && code <= 0x209)
      {
        m.Result = IntPtr.Zero;
        return;
      }

      base.WndProc(ref m);
    }
  }

  string current, painted;
  int count, lastDpi;
  Rectangle lastBounds, paintedArea, buttonArea;
  GraphicsPath surface;
  long since, enteredAt;
  // The transparent speech window deliberately receives no mouse events.
  // Hit-test its painted path against the same cursor sample as the pet.
  bool IsOver(Point p)
  {
    if (!Visible || surface == null || !paintedArea.Contains(p) || lastDpi <= 0)
      return false;
    float scale = 96f / lastDpi;
    return surface.IsVisible((p.X - paintedArea.Left) * scale, (p.Y - paintedArea.Top) * scale);
  }

  void SetSurface(Rectangle region, int dpi, float tail, bool side, bool right)
  {
    if (surface != null)
      surface.Dispose();
    surface = Ball(region.Width * 96f / dpi, tail, side, right);
    paintedArea = region;
    buttonArea = ButtonBox(region.Size, dpi, side, right);
    buttonArea.Offset(region.Location);
  }

  void UpdateButton(Point mouse, long now)
  {
    if (IsOver(mouse))
    {
      if (!close.Visible)
        enteredAt = now;
      close.Place(this, buttonArea);
    }
    else if (close.Visible && !close.Held)
    {
      close.Remove();
    }
  }

  void ClearSurface()
  {
    if (surface != null)
    {
      surface.Dispose();
      surface = null;
    }

    paintedArea = buttonArea = Rectangle.Empty;
  }

  internal Speech()
  {
    close = new CloseButton(delegate
    {
      HideLine();
      var action = Dismissed;
      if (action != null)
        action();
    });
    Text = "小白 · 说话";
    FormBorderStyle = FormBorderStyle.None;
    AutoScaleMode = AutoScaleMode.None;
    StartPosition = FormStartPosition.Manual;
  }

  internal static string Words(Mode state)
  {
    switch (state)
    {
      case Mode.Think:
        return "让我想想…";
      case Mode.Type:
        return "我在写代码";
      case Mode.Shell:
        return "我在执行命令";
      case Mode.Read:
        return "我在翻文件";
      case Mode.Search:
        return "我去找找线索";
      case Mode.Fix:
        return "我来看看哪里出错了";
      case Mode.Ask:
        return "这一步想请你确认";
      case Mode.Happy:
        return "做完啦，来看看吧！";
      case Mode.Fail:
        return "遇到问题了，来看一下";
      default:
        return null;
    }
  }

  // Keep the tail pointed at the pet. If there is no room above, move beside her.
  internal static Rectangle PositionFor(Rectangle pet, Rectangle screen, int dpi, string words, out float tail, out bool side, out bool right)
  {
    float f = dpi / 96f;
    int h = (int)Math.Ceiling((2 * Pad + Body + Tip) * f);
    int cx = pet.Left + pet.Width / 2;
    int top = pet.Top + (int)(pet.Height * .105f) - h;
    side = top < screen.Top;
    right = false;
    int width = (int)Math.Ceiling((Math.Max(73, words.Length * 13.5 + 27) + CloseSpan + 2 * Pad + (side ? Tip : 0)) * f);
    int left = cx - width / 2;
    if (side)
    {
      right = screen.Right - pet.Right > pet.Left - screen.Left;
      left = right ? pet.Right - (int)(pet.Width * .1f) : pet.Left + (int)(pet.Width * .1f) - width;
      top = pet.Top + (int)(pet.Height * .22f) - h / 2;
    }

    top = Math.Max(screen.Top, Math.Min(top, screen.Bottom - h));
    left = Math.Max(screen.Left, Math.Min(left, screen.Right - width));
    tail = Math.Max(Pad + 20, Math.Min((cx - left) / f, width / f - Pad - 20));
    return new Rectangle(left, top, width, h);
  }

  static GraphicsPath Ball(float w, float tail, bool side, bool right)
  {
    float l = Pad + (side && right ? Tip : 0), t = Pad + (side ? Tip / 2 : 0), r = w - Pad - (side && !right ? Tip : 0), b = t + Body;
    float mid = (t + b) / 2, diam = 25;
    var p = new GraphicsPath();
    p.AddArc(l, t, diam, diam, 180, 90);
    p.AddArc(r - diam, t, diam, diam, 270, 90);
    if (side && !right)
    {
      p.AddLine(r, mid - 5, r, mid - 5);
      p.AddBezier(r, mid - 5, r + 2, mid - 3, r + 5, mid - 1, r + Tip, mid);
      p.AddBezier(r + Tip, mid, r + 5, mid + 1, r + 2, mid + 3, r, mid + 5);
    }

    p.AddArc(r - diam, b - diam, diam, diam, 0, 90);
    if (!side)
    {
      p.AddLine(tail + 7, b, tail + 7, b);
      p.AddBezier(tail + 7, b, tail + 4, b + 1, tail + 3, b + 5, tail, b + Tip);
      p.AddBezier(tail, b + Tip, tail - 3, b + 5, tail - 4, b + 1, tail - 7, b);
    }

    p.AddArc(l, b - diam, diam, diam, 90, 90);
    if (side && right)
    {
      p.AddLine(l, mid + 5, l, mid + 5);
      p.AddBezier(l, mid + 5, l - 2, mid + 3, l - 5, mid + 1, l - Tip, mid);
      p.AddBezier(l - Tip, mid, l - 5, mid - 1, l - 2, mid - 3, l, mid - 5);
    }

    p.CloseFigure();
    return p;
  }

  internal static Bitmap Render(Size size, int dpi, float tail, bool side, bool right, string words, int shown)
  {
    float scale = dpi / 96f, w = size.Width / scale;
    var img = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
    using (var g = Graphics.FromImage(img))
    using (var p = Ball(w, tail, side, right))
    {
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.ScaleTransform(scale, scale);
      g.TranslateTransform(0, 1.6f);
      for (int k = 5; k >= 1; k--)
      {
        using (var shadow = new Pen(Color.FromArgb(3 + (5 - k) * 2, 59, 33, 91), k * 1.8f))
        {
          shadow.LineJoin = LineJoin.Round;
          g.DrawPath(shadow, p);
        }
      }

      g.TranslateTransform(0, -1.6f);
      using (var fill = new SolidBrush(Color.FromArgb(255, 255, 253, 255)))
        g.FillPath(fill, p);
      using (var stroke = new Pen(Color.FromArgb(167, 145, 204), 1.1f))
      {
        stroke.LineJoin = LineJoin.Round;
        g.DrawPath(stroke, p);
      }

      g.ResetTransform();
      g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
      using (var font = new Font("Microsoft YaHei UI", 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
      using (var ink = new SolidBrush(Color.FromArgb(58, 40, 81)))
      using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
      {
        fmt.FormatFlags |= StringFormatFlags.NoWrap;
        var sz = g.MeasureString(words, font, 2000, fmt);
        // The text stays centered, even as the separate button appears.
        float cx = (size.Width + (side ? (right ? Tip : -Tip) * scale : 0)) / 2f;
        float cy = (Pad + Body / 2f + (side ? Tip / 2f : 0f)) * scale;
        var origin = new PointF((float)Math.Round(cx - sz.Width / 2), (float)Math.Round(cy - sz.Height / 2));
        g.DrawString(words.Substring(0, Math.Min(shown, words.Length)), font, ink, origin, fmt);
      }
    }

    return img;
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
    {
      ClearSurface();
      if (close != null)
        close.Dispose();
    }

    base.Dispose(disposing);
  }

  internal void HideLine()
  {
    if (close.Visible)
      close.Remove();
    ClearSurface();
    if (Visible)
      Hide();
    current = null;
    painted = null;
    count = 0;
  }

  internal void Tell(Rectangle avatar, int dpi, Mode mode, string hint, long now, Point mouse)
  {
    string phrase = hint ?? Words(mode);
    if (phrase == null)
    {
      HideLine();
      return;
    }

    bool urgent = mode == Mode.Ask || mode == Mode.Fail || mode == Mode.Happy;
    // Allow time to cross from the text to the button without chasing it.
    // Once the pointer rests on the text, narration continues normally.
    bool over = IsOver(mouse);
    bool aiming = over && (!close.Visible || now - enteredAt < 450 || buttonArea.Contains(mouse));
    if (phrase != current && (current == null || (!close.Held && !aiming && (urgent || now - since >= 1250))))
    {
      since = now;
      current = phrase;
    }

    int length = Math.Min(current.Length, 1 + (int)((now - since) / 57));
    if (Visible && current == painted && lastBounds == avatar && lastDpi == dpi && count == length)
    {
      // Hover is independent of changes to the typewriter animation.
      UpdateButton(mouse, now);
      return;
    }

    float tail;
    bool side, right;
    Rectangle region = PositionFor(avatar, Screen.FromRectangle(avatar).WorkingArea, dpi, current, out tail, out side, out right);
    using (Bitmap img = Render(region.Size, dpi, tail, side, right, current, length))
    {
      IntPtr bm = img.GetHbitmap(Color.FromArgb(0)), dc = CreateCompatibleDC(IntPtr.Zero), old = SelectObject(dc, bm);
      try
      {
        var sz = region.Size;
        var dest = region.Location;
        var orig = Point.Empty;
        var blend = new Blend
        {
          alpha = 255,
          format = 1
        };
        if (!Visible)
        {
          Bounds = region;
          Show();
        }

        if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref dest, ref sz, dc, ref orig, 0, ref blend, 2))
        {
          HideLine();
          return;
        }

        if (surface == null || paintedArea != region || lastBounds != avatar || lastDpi != dpi)
          SetSurface(region, dpi, tail, side, right);
        count = length;
        lastBounds = avatar;
        lastDpi = dpi;
        painted = current;
        UpdateButton(mouse, now);
      }
      finally
      {
        SelectObject(dc, old);
        DeleteDC(dc);
        DeleteObject(bm);
      }
    }
  }
}
