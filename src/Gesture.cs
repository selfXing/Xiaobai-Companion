using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Pointer events belong to the visible pixels of this layered window. A mouse
// move without a preceding press cannot start or restart a one-shot animation.
sealed partial class Gaze
{
  const int MoveMsg = 0x200, LeftDown = 0x201, LeftUp = 0x202, LeftDouble = 0x203;
  const int RightDown = 0x204, RightUp = 0x205, RightDouble = 0x206;
  const int TapLimit = 450, JumpDuration = 840;
  const int NativeBase = 64, JumpFrame = NativeBase + 4 * 8;
  [DllImport("user32.dll")]
  static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")]
  static extern bool ScreenToClient(IntPtr h, ref Point p);
  [DllImport("user32.dll")]
  static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
  enum Button
  {
    None,
    Left,
    Right
  }

  Button pressed;
  bool crossed, dragging, toLeft, nativeMenu;
  int threshold, physicalButton;
  long pressAt, dragAt, jumpAt = -JumpDuration, settleUntil;
  Point anchor, lastMove, tapLocation;
  long tapped = -9000;
  // The native avatar, toolbar and activity stack update independently.
  // A fresh stable layout, not the first partial movement, ends the mask.
  Companion.Target dropSource, dropSample;
  long dropStart, stableFrom;
  void ProtectDrop(Companion.Target t, long now)
  {
    dropSource = t;
    dropSample = null;
    dropStart = stableFrom = now;
  }

  bool Protecting(Companion.Target t, long now)
  {
    if (dropSource == null)
      return false;
    long elapsed = now - dropStart;
    if (t == null || t.window != dropSource.window || t.pid != dropSource.pid || t.inputFocused || elapsed >= 1300)
    {
      dropSource = dropSample = null;
      return false;
    }

    if (t.seen <= dropStart || t == dropSample)
      return true;
    bool stable = dropSample != null && t.bounds == dropSample.bounds && t.pills == dropSample.pills && t.controls == dropSample.controls && !t.editing;
    if (!stable)
      stableFrom = t.seen;
    dropSample = t;
    bool pending = t.bounds == dropSource.bounds || (!dropSource.pills.IsEmpty && t.pills.IsEmpty);
    if (!stable || elapsed < 350 || t.seen - stableFrom < 120 || (pending && elapsed < 850))
      return true;
    dropSource = dropSample = null;
    return false;
  }

  Rectangle origin, carried;
  IntPtr owner;
  int ownerPid;
  bool IsDown
  {
    get
    {
      return pressed != Button.None;
    }
  }

  bool Jumping(long now)
  {
    return now >= jumpAt && now - jumpAt < JumpDuration;
  }

  static int Eight(long elapsed, int perFrame)
  {
    return (int)Math.Min(7, (elapsed % (perFrame * 8 + 100)) / perFrame);
  }

  static int Slop(int dpi)
  {
    return Math.Max(5, (5 * dpi + 95) / 96);
  }

  static bool Beyond(Point a, Point b, int px)
  {
    return Math.Abs(a.X - b.X) >= px || Math.Abs(a.Y - b.Y) >= px;
  }

  static bool Owned(Companion.Target t, IntPtr h, int expected)
  {
    int pid;
    if (t != null && t.solo)
      return h == IntPtr.Zero && expected == -1;
    return t != null && t.window == h && !t.editing && Companion.Visible(h) && GetWindowThreadProcessId(h, out pid) != 0 && pid == expected;
  }

  // The overlay keeps drawing during a drag. Only commit the displacement on
  // release, and only to the same verified native pet HWND. No system input.
  static IntPtr Pack(Point p)
  {
    return (IntPtr)((p.Y << 16) | (p.X & 65535));
  }

  static bool SendNative(Companion.Target t, Point displacement, bool right)
  {
    Point a = new Point(t.bounds.Left + t.bounds.Width / 2, t.bounds.Top + t.bounds.Height / 2);
    if (!ScreenToClient(t.window, ref a))
      return false;
    Point b = a;
    b.Offset(displacement);
    if (b.X < short.MinValue || b.X > short.MaxValue || b.Y < short.MinValue || b.Y > short.MaxValue)
      return false;
    IntPtr start = Pack(a), end = Pack(b), button = (IntPtr)(right ? 2 : 1);
    if (!PostMessage(t.window, MoveMsg, IntPtr.Zero, start) || !PostMessage(t.window, right ? RightDown : LeftDown, button, start))
      return false;
    bool ok = right || PostMessage(t.window, MoveMsg, button, end);
    return PostMessage(t.window, right ? RightUp : LeftUp, IntPtr.Zero, end) && ok;
  }

  void ForgetPress()
  {
    pressed = Button.None;
    dragging = crossed = false;
    physicalButton = 0;
    if (Capture)
      Capture = false;
  }

  void ResetPointer()
  {
    if (IsDown)
      ForgetPress();
    settleUntil = 0;
    jumpAt = -JumpDuration;
    dropSource = dropSample = null;
  }

  void Press(Button b, Point p, long now, bool shift)
  {
    var t = Companion.target;
    if (IsDown || !Visible || paused || menu.Visible || now < restoreUntil || t == null || t.editing || now - t.seen > 1900 || !paintedBounds.Contains(p) || (!t.solo && !Companion.Visible(t.window)))
      return;
    if (trip.Active)
    {
      if (b == Button.Right)
        NestPanel(trip.InBed);
      else if (b == Button.Left)
        WakeGuest(t, now);
      return;
    }

    if (flight.active)
    {
      StopAt(t, paintedBounds, now);
      return;
    }

    if (t.bounds != paintedBounds && !dragon.Grown)
      return;
    owner = t.window;
    if (t.solo)
      ownerPid = -1;
    else if (GetWindowThreadProcessId(owner, out ownerPid) == 0 || ownerPid != t.pid)
      return;
    origin = t.bounds;
    flight.Grab(p, now);
    pressed = b;
    anchor = lastMove = p;
    pressAt = now;
    threshold = Slop(t.dpi);
    nativeMenu = !t.solo && (!card.direct || shift);
    crossed = dragging = false;
    Capture = true;
    if (!Capture)
    {
      ForgetPress();
      return;
    }

    int vk = (b == Button.Left) != SystemInformation.MouseButtonsSwapped ? 1 : 2;
    physicalButton = Companion.GetAsyncKeyState(vk) < 0 ? vk : 0;
    card.ClickAway(p);
    timer.Interval = 16;
  }

  // A non-activating window may stop receiving move/up messages when the
  // cursor leaves it quickly. Only sample during a physical press we saw.
  // A missing button-up can finish a drag, but can never create a tap.
  void CheckCapture(Point p, long now)
  {
    if (!IsDown || physicalButton == 0)
      return;
    if (!Capture)
    {
      ForgetPress();
      return;
    }

    if (Companion.GetAsyncKeyState(physicalButton) < 0)
      Track(p, now);
    else if (dragging)
      Release(pressed, p, now);
    else if (now - pressAt > TapLimit)
      ForgetPress();
  }

  void Track(Point p, long now)
  {
    if (!IsDown)
      return;
    if (!crossed && Beyond(anchor, p, threshold))
    {
      crossed = true;
      if (pressed == Button.Left)
      {
        tapped = -9000;
        life.Clear();
        CancelSpells();
        dragging = true;
        dragAt = now;
        toLeft = p.X < anchor.X;
        jumpAt = -JumpDuration;
        speech.HideLine();
      }
    }

    if (!dragging)
      return;
    flight.Track(p, now, origin.Width);
    if (Math.Abs(p.X - lastMove.X) >= 2)
    {
      toLeft = p.X < lastMove.X;
      lastMove = p;
    }

    carried = origin;
    carried.Offset(p.X - anchor.X, p.Y - anchor.Y);
  }

  void Release(Button b, Point p, long now)
  {
    if (b != pressed)
      return;
    Track(p, now);
    bool moved = crossed;
    var t = Companion.target;
    bool valid = Owned(t, owner, ownerPid) && t.bounds == origin && now - t.seen <= 1900 && !paused && now >= restoreUntil && !menu.Visible;
    ForgetPress();
    if (!valid)
      return;
    if (b == Button.Right)
    {
      if (moved)
        return;
      tapped = -9000;
      life.Clear();
      CancelSpells();
      if (nativeMenu)
      {
        SendNative(t, Point.Empty, true);
        return;
      }

      card.Attach(t);
      card.Home();
      return;
    }

    if (moved)
    {
      var area = Screen.FromPoint(p).WorkingArea;
      carried.X = Math.Max(area.Left, Math.Min(carried.X, area.Right - carried.Width));
      carried.Y = Math.Max(area.Top, Math.Min(carried.Y, area.Bottom - carried.Height));
      if (!Beyond(origin.Location, carried.Location, threshold))
        return;
      if (bed.Visible && bed.scene.Contains(p) && !Urgent(t))
      {
        RequestVisit(VisitPlace.Nap, false);
        return;
      }

      if (!LetGo(t, area, now))
        CommitMove(t, carried, now);
    }
    else if (now >= pressAt && now - pressAt <= TapLimit && (origin.Contains(p) || dragon.Grown && paintedBounds.Contains(p)))
    {
      lastAttention = now;
      if (dragon.Tap(p, origin, now))
        return;
      if (now >= tapped && now - tapped <= SystemInformation.DoubleClickTime && !Beyond(p, tapLocation, Math.Max(6, threshold)))
      {
        tapped = -9000;
        jumpAt = -JumpDuration;
        ShowChat();
        return;
      }

      tapped = now;
      tapLocation = p;
      life.Clear();
      CancelSpells();
      jumpAt = now;
    }
  }

  void CommitMove(Companion.Target t, Rectangle target, long now)
  {
    owner = t.window;
    ownerPid = t.pid;
    origin = t.bounds;
    carried = target;
    if (t.solo)
    {
      carried = Bound(target, Screen.FromRectangle(target).WorkingArea);
      t.bounds = carried;
      settleUntil = 0;
      RememberLocation(carried, t.dpi);
      profile.Flush(true);
      return;
    }

    // Apply the transient mask before the native client can repaint.
    bool covered = mask.Apply(t, true, true, true, true);
    if (covered)
      ProtectDrop(t, now);
    if (SendNative(t, new Point(carried.X - origin.X, carried.Y - origin.Y), false))
    {
      settleUntil = now + 800;
      Companion.RefreshAfterDrag();
    }
    else if (covered)
    {
      dropSource = dropSample = null;
    }
  }

  // The timer still advances the underlying task. Returning from a gesture
  // reveals the current frame of that task, even if the task changed meanwhile.
  int OverlayFrame(int n, Companion.Target t, long now, ref Rectangle draw)
  {
    bool same = t.window == owner && t.pid == ownerPid;
    if (IsDown && (!same || t.bounds != origin))
      ForgetPress();
    if (!same || !Beyond(t.bounds.Location, carried.Location, 3))
      settleUntil = 0;
    if (dragging || now < settleUntil)
      draw = carried;
    if (dragging)
      return flight.Suspension(now, dragAt, NativeBase + (toLeft ? 16 : 8) + Eight(now - dragAt, 120));
    if (Jumping(now))
      return JumpFrame + (int)Math.Min(4, (now - jumpAt) / 140);
    return n;
  }

  protected override void WndProc(ref Message msg)
  {
    int code = msg.Msg;
    if (code == 0x21)
    {
      msg.Result = (IntPtr)3;
      return;
    } // MA_NOACTIVATE

    if ((code == 0x215 || code == 0x1f) && IsDown)
      ForgetPress(); // lost capture or WM_CANCELMODE
    if (code >= MoveMsg && code <= RightDouble)
    {
      // Signed client coordinates also work outside the window while captured.
      int v = unchecked((int)msg.LParam.ToInt64());
      Point p = PointToScreen(new Point((short)v, (short)(v >> 16)));
      long now = Companion.time.ElapsedMilliseconds;
      if (code == MoveMsg)
      {
        if (IsDown)
          Track(p, now);
      }
      else if (code == LeftUp || code == RightUp)
        Release(code == LeftUp ? Button.Left : Button.Right, p, now);
      else if (IsDown)
        ForgetPress();
      else
        Press(code == LeftDown || code == LeftDouble ? Button.Left : Button.Right, p, now, (msg.WParam.ToInt64() & 4) != 0);
      msg.Result = IntPtr.Zero;
      return;
    }

    base.WndProc(ref msg);
  }
}

internal static class Quiet
{
  [StructLayout(LayoutKind.Sequential)]
  struct Last
  {
    public uint size, stamp;
  }

  [DllImport("user32.dll")]
  static extern bool GetLastInputInfo(ref Last x);
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern bool GetWindowRect(IntPtr w, out Rectangle r);
  [DllImport("shell32.dll")]
  static extern int SHQueryUserNotificationState(out int state);
  internal static bool Available()
  {
    Last li = new Last
    {
      size = 8
    };
    if (!GetLastInputInfo(ref li) || unchecked((uint)Environment.TickCount - li.stamp) > 75000)
      return false;
    int state;
    if (SHQueryUserNotificationState(out state) == 0 && state != 5)
      return false;
    IntPtr h = GetForegroundWindow();
    Rectangle r;
    if (h == IntPtr.Zero || !GetWindowRect(h, out r))
      return false;
    var s = Screen.FromHandle(h).Bounds;
    return !(r.X <= s.X && r.Y <= s.Y && r.Width >= s.Right && r.Height >= s.Bottom);
  }
}
