using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;

internal enum VisitPlace
{
  None,
  Nap,
  Crystal,
  Ledge
}

internal enum VisitStep
{
  None,
  Flying,
  Settled,
  Waking,
  Returning
}

// The guest takes a visual trip, never a native drag. Its original window,
// saved position, hit target and Codex controls are left intact.
internal sealed class NestTrip
{
  internal readonly Flight trip = new Flight();
  internal VisitPlace place;
  internal VisitStep step;
  internal long since;
  internal bool voluntary;
  internal Rectangle rest, point;
  internal IntPtr frame;
  internal Rectangle frameArea;
  internal bool Active
  {
    get
    {
      return step != VisitStep.None;
    }
  }

  internal bool InBed
  {
    get
    {
      return Active && place != VisitPlace.Ledge && (step == VisitStep.Settled || step == VisitStep.Waking);
    }
  }

  internal bool Flying
  {
    get
    {
      return step == VisitStep.Flying || step == VisitStep.Returning;
    }
  }

  internal void Stop()
  {
    trip.active = false;
    step = VisitStep.None;
    place = VisitPlace.None;
    frame = IntPtr.Zero;
  }

  internal void Start(Companion.Target t, VisitPlace want, Rectangle where, long now, bool bySelf)
  {
    place = want;
    voluntary = bySelf;
    step = VisitStep.Flying;
    since = now;
    rest = where;
    point = t.bounds;
    trip.Start(t, t.bounds, where, Screen.FromRectangle(t.bounds).WorkingArea, now, true);
  }

  internal void Return(Companion.Target t, long now)
  {
    if (!Active || step == VisitStep.Returning)
      return;
    step = VisitStep.Returning;
    since = now;
    trip.Start(t, point, t.bounds, Screen.FromRectangle(point).WorkingArea, now, true);
  }

  internal void Wake(Companion.Target t, long now)
  {
    if (!Active || step == VisitStep.Returning)
      return;
    if (step == VisitStep.Settled && place == VisitPlace.Nap)
    {
      step = VisitStep.Waking;
      since = now;
    }
    else
      Return(t, now);
  }

  internal void Step(Companion.Target t, Rectangle bed, long now)
  {
    if (!Active)
      return;
    if (!trip.Same(t))
    {
      Stop();
      return;
    }

    if (place != VisitPlace.Ledge && step != VisitStep.Returning)
    {
      rest = NestArt.Guest(bed, t.bounds.Size);
      if (step == VisitStep.Flying)
        trip.to = rest;
    }

    if (Flying)
    {
      point = trip.At(now);
      if (now < trip.finish)
        return;
      if (step == VisitStep.Returning)
      {
        Stop();
        return;
      }

      since = now;
      step = VisitStep.Settled;
      trip.active = false;
    }

    point = rest;
    if (step == VisitStep.Waking && now - since >= 8370 || place == VisitPlace.Ledge && now - since >= 16000 || place == VisitPlace.Crystal && now - since >= 11500)
      Return(t, now);
  }

  internal int Pose(long now, int tempo, out string title, ref ExpressionFrame mood)
  {
    long age = Math.Max(0, now - since);
    if (Flying)
    {
      title = step == VisitStep.Returning ? "飞回来啦" : place == VisitPlace.Ledge ? "飞向窗沿" : "回小窝";
      return trip.Sprite(now);
    }

    if (place == VisitPlace.Ledge)
    {
      title = "在窗沿晃腿";
      return IdleMotion.Swing(age, tempo);
    }

    if (place == VisitPlace.Crystal)
    {
      title = "研究水晶球";
      mood = new ExpressionFrame
      {
        pose = Performance.Orb,
        elapsed = age
      };
      return mood.pose;
    }

    if (step == VisitStep.Waking)
    {
      if (age < 2040)
      {
        title = "揉揉眼睛";
        mood = new ExpressionFrame
        {
          pose = Performance.Wake,
          elapsed = age
        };
        return mood.pose;
      }

      if (age < 4100)
      {
        title = "伸个懒腰";
        return new[]
        {
          44,
          45,
          46,
          46,
          47
        }[Math.Min(4, (int)((age - 2040) / 412))];
      }

      if (age < 6140)
      {
        title = "理理头发";
        return new[]
        {
          128,
          129,
          130,
          130,
          129,
          128
        }[Math.Min(5, (int)((age - 4100) / 340))];
      }

      title = "梳梳尾巴";
      return new[]
      {
        132,
        133,
        134,
        135,
        135,
        134,
        133,
        132
      }[Math.Min(7, (int)((age - 6140) / 279))];
    }

    title = "在小窝打盹";
    return IdleMotion.Nap(age, tempo);
  }

  // Frame is in actual screen coordinates. Keep the controls on the right
  // and the pointer clear, and require vertical space on this monitor.
  internal static bool Seat(Rectangle window, Rectangle area, Size actor, Point pointer, out Rectangle target)
  {
    target = Rectangle.Empty;
    if (window.Width < actor.Width * 2.0 || window.Height < Math.Max(90, actor.Height * .55) || window.Top < area.Top + actor.Height * .85 || window.Top >= area.Bottom - actor.Height * .3)
      return false;
    foreach (float fraction in new[]
    {
      .29f,
      .54f,
      .15f
    }

    )
    {
      int x = window.Left + (int)(window.Width * fraction) - actor.Width / 2;
      var r = new Rectangle(x, window.Top - (int)Math.Round(actor.Height * .82), actor.Width, actor.Height);
      if (r.Left < window.Left + 14 || r.Right > window.Right - 100 || !area.Contains(r) || Rectangle.Inflate(r, 28, 28).Contains(pointer))
        continue;
      target = r;
      return true;
    }

    return false;
  }
}

sealed partial class Gaze
{
  readonly NestArt nestArt = new NestArt();
  readonly NestTrip trip = new NestTrip();
  MoonHome bed;
  long considerVisit = 69000, checkBedMonitor, checkLedge, napAgain;
  bool tucked, wasTucked;
  Rectangle lastBed;
  static readonly int petProcess = Process.GetCurrentProcess().Id;
  [DllImport("user32.dll")]
  static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll", EntryPoint = "IsIconic")]
  static extern bool LedgeMinimized(IntPtr h);
  [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
  static extern int LedgeStyle(IntPtr h, int index);
  internal static bool Ledge(IntPtr h, out Rectangle frame)
  {
    frame = Rectangle.Empty;
    if (h == IntPtr.Zero || h == GetShellWindow() || h == GetDesktopWindow() || !Companion.Visible(h) || IsZoomed(h) || LedgeMinimized(h))
      return false;
    int pid;
    if (GetWindowThreadProcessId(h, out pid) == 0 || pid == petProcess || (LedgeStyle(h, -20) & 0x80) != 0)
      return false;
    if ((LedgeStyle(h, -16) & 0x00c00000) != 0x00c00000)
      return false;
    Rectangle raw;
    if (!GetWindowRect(h, out raw))
      return false;
    frame = Rectangle.FromLTRB(raw.X, raw.Y, raw.Width, raw.Height);
    return frame.Width > 0 && frame.Height > 0;
  }

  int Decor
  {
    get
    {
      int bits = 0;
      for (int i = 0; i < 4; i++)
        if (dragon.book.Own(i) && profile.Yes("showItem." + i) && !(i == 3 && trip.InBed && trip.place == VisitPlace.Crystal))
          bits |= 1 << i;
      return bits;
    }
  }

  void PlaceBed(Companion.Target t, long now, bool reset = false)
  {
    if (t == null || paused || t.editing || !profile.Yes("nest") || now < restoreUntil)
    {
      if (bed.Visible)
        bed.Stow();
      return;
    }

    if (bed.Held)
      return;
    var next = bed.scene;
    if (reset || next.IsEmpty || next.Size != NestArt.SizeFor(t.bounds.Width))
    {
      next = bed.Position(t.bounds, reset);
    }
    else if (now >= checkBedMonitor)
    {
      checkBedMonitor = now + 2300;
      next = MoonHome.ClampBed(next, Screen.FromRectangle(next).WorkingArea);
    }

    bed.Present(next, Decor, Visible ? Handle : IntPtr.Zero);
    if (reset)
      bed.Remember();
  }

  void CloseBed()
  {
    if (bed != null && bed.Visible)
      bed.Stow();
    trip.Stop();
    tucked = false;
    wasTucked = false;
  }

  void BedTouch(bool menuRequested)
  {
    var t = Companion.target;
    if (t == null || paused || t.editing)
      return;
    if (menuRequested)
    {
      NestPanel(true);
      return;
    }

    if (trip.Active)
    {
      WakeGuest(t, Companion.time.ElapsedMilliseconds);
      return;
    }

    RequestVisit(VisitPlace.Nap, false);
  }

  void WakeGuest(Companion.Target t, long now)
  {
    lastAttention = now;
    life.lastPlay = now;
    napAgain = now + 42000;
    life.nextIdle = now + 34000;
    life.Together(DateTime.Now);
    card.Reset();
    trip.Wake(t, now);
    timer.Interval = 18;
  }

  bool RequestVisit(VisitPlace choice, bool voluntary)
  {
    var t = Companion.target;
    long now = Companion.time.ElapsedMilliseconds;
    if (t == null || t.editing || paused || flight.active || IsDown || dragging || now < restoreUntil)
      return false;
    if (Urgent(t))
    {
      if (!voluntary)
        card.WaitForUser();
      return false;
    }

    var home = choice != VisitPlace.Ledge;
    Rectangle spot;
    if (home)
    {
      if (!profile.Yes("nest"))
      {
        if (voluntary)
          return false;
        profile.Set("nest", true);
        profile.Flush(true);
      }

      PlaceBed(t, now);
      if (!bed.Visible)
        return false;
      spot = NestArt.Guest(bed.scene, t.bounds.Size);
    }
    else
    {
      IntPtr window = GetForegroundWindow();
      Rectangle frame;
      if (!Ledge(window, out frame) || !NestTrip.Seat(frame, Screen.FromRectangle(frame).WorkingArea, t.bounds.Size, Cursor.Position, out spot))
      {
        if (!voluntary)
          card.NoLedge();
        return false;
      }

      trip.frame = window;
      trip.frameArea = frame;
    }

    life.Clear();
    CancelSpells();
    previewEnd = 0;
    card.Reset();
    ResetPointer();
    speech.HideLine();
    edgeUntil = 0;
    if (!voluntary)
    {
      life.Together(DateTime.Now);
      life.lastPlay = now;
      lastAttention = now;
    }

    considerVisit = now + life.rng.Next(240000, 415000);
    trip.Start(t, choice, spot, now, voluntary);
    timer.Interval = 16;
    return true;
  }

  void VisitScene(Companion.Target t, long now, Mode task, bool important, Point mouse, bool down)
  {
    PlaceBed(t, now);
    if (important || t.editing || paused || flight.active || IsDown || dragging || now < restoreUntil || dragon.Casting || previewEnd > now || life.manual || CurrentFace(now).pose != 0 || (trip.Active && trip.place != VisitPlace.Ledge && !bed.Visible))
    {
      trip.Stop();
      return;
    }

    if (trip.Active)
    {
      bool work = task != Mode.None && task != Mode.Sleep;
      if ((work && trip.voluntary) || card.Reaction(now) != Mode.None || InsideDialog && trip.voluntary)
      {
        trip.Stop();
        return;
      }

      if (trip.place == VisitPlace.Ledge && now >= checkLedge && trip.step != VisitStep.Returning)
      {
        checkLedge = now + 120;
        Rectangle actual;
        if (GetForegroundWindow() != trip.frame || !Ledge(trip.frame, out actual) || actual != trip.frameArea || Rectangle.Inflate(trip.point, 8, 8).Contains(mouse) && down)
          trip.Return(t, now);
      }

      if (trip.voluntary && trip.place == VisitPlace.Nap && trip.step == VisitStep.Settled && (task != Mode.Sleep || !nap))
        WakeGuest(t, now);
      trip.Step(t, bed.scene, now);
      return;
    }

    if (InsideDialog || down || bed.Held || menu.Visible || card.Active || Jumping(now) || now < settleUntil || dragon.Active || card.focusEnd > now || card.snooze > now || card.Reaction(now) != Mode.None || life.manual)
      return;
    if (task == Mode.Sleep && now >= napAgain && nap && bed.Visible && profile.Yes("autoNest") && (!profile.Yes("immersive") || !CoveredByFullscreen(t.bounds)))
    {
      RequestVisit(VisitPlace.Nap, true);
      return;
    }

    if (task == Mode.None && now >= considerVisit && life.action == Habit.None && CanBePlayful(now) && profile.Yes("habits") && !Rectangle.Inflate(t.bounds, 40, 40).Contains(mouse) && Quiet.Available())
    {
      considerVisit = now + life.rng.Next(185000, 340000);
      bool perch = profile.Yes("ledge") && profile.Yes("perch"), study = profile.Yes("autoNest") && bed.Visible;
      bool ledgeFirst = perch && (!study || life.rng.Next(2) == 0);
      if (ledgeFirst && RequestVisit(VisitPlace.Ledge, true))
        return;
      if (study)
        RequestVisit(VisitPlace.Crystal, true);
    }
  }

  Bitmap GuestPixels(Bitmap frame, Rectangle actor)
  {
    Bitmap b = performance.pose != 0 ? Skin.Animate(frame, performance) : null;
    if (!tucked)
      return b;
    try
    {
      return NestArt.Tuck(b ?? frame, actor, bed.scene);
    }
    finally
    {
      if (b != null)
        b.Dispose();
    }
  }

  void PauseConversation()
  {
    if (chatWindow != null && !chatWindow.IsDisposed)
      chatWindow.PauseListening();
  }
}

internal sealed partial class ChatWindow
{
  internal void PauseListening()
  {
    if (live.Active)
      StopLive("伙伴已暂停，麦克风已关。");
    if (recognizer != null)
      CloseMic();
    StopPlayback();
  }
}
