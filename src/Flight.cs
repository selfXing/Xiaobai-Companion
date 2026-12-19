using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class Flight
{
  internal bool active, automatic;
  internal Rectangle from, to, source;
  internal long begun, finish;
  internal IntPtr window;
  internal int pid;
  internal float drift;
  long sampleTime;
  Point last;
  float velocity, bob, omega;
  internal void Grab(Point p, long now)
  {
    last = p;
    velocity = bob = omega = 0;
    sampleTime = now;
  }

  internal void Track(Point p, long now, int size)
  {
    float dt = Math.Max(.006f, Math.Min(.066f, (now - sampleTime) * .001f));
    float speed = (p.X - last.X) * 192f / (dt * Math.Max(30, size));
    velocity += (speed - velocity) * (1 - (float)Math.Exp(-dt * 21));
    float target = Dragon.Cap(-velocity * .00185f, -1, 1);
    int n = 1 + (int)(dt / .013f);
    for (int k = 0; k < n; k++)
    {
      float step = dt / n;
      omega += (168 * (target - bob) - 14 * omega) * step;
      bob += omega * step;
    }

    last = p;
    sampleTime = now;
  }

  internal int Suspension(long now, long dragged, int fallback)
  {
    if (now - dragged < 75)
      return fallback;
    if (Math.Abs(bob) > .19f)
      return bob < 0 ? 160 : 162;
    return (now - dragged) / 520 % 2 == 0 ? 161 : 163;
  }

  internal static bool HighEnough(Rectangle origin, Rectangle release, Rectangle area)
  {
    return origin.Top - release.Top >= release.Height * .66 && release.Top <= area.Top + area.Height * .36 && area.Bottom - release.Bottom > release.Height * .75;
  }

  internal void Start(Companion.Target t, Rectangle start, Rectangle dest, Rectangle area, long now, bool voluntary)
  {
    from = start;
    to = dest;
    source = t.bounds;
    window = t.window;
    pid = t.pid;
    active = true;
    automatic = voluntary;
    float travel = (float)Math.Sqrt(Math.Pow(start.X - dest.X, 2) + Math.Pow(start.Y - dest.Y, 2));
    drift = Math.Min(23f, Math.Min(start.Left - area.Left, area.Right - start.Right));
    drift = Math.Max(0, drift) * (velocity > 0 ? 1 : -1);
    begun = now;
    finish = now + (int)(voluntary ? Dragon.Cap(520 + travel * .91f, 690, 1850) : Dragon.Cap(690 + travel * 1.82f, 1060, 3200));
  }

  internal bool Same(Companion.Target t)
  {
    return t != null && window == t.window && pid == t.pid && t.bounds == source && !t.editing;
  }

  internal Rectangle At(long now)
  {
    double u = Dragon.Cap((now - begun) / (float)Math.Max(1, finish - begun));
    // Gravity and linear air resistance until the final wing beats brake the fall.
    double x = u * u * (3 - 2 * u), y = x;
    if (!automatic)
    {
      y = (u - .12 * (1 - Math.Exp(-u / .12))) / .8800288;
      if (y > .76)
      {
        double q = (y - .76) / .24;
        y = .76 + .24 * (q + q * q - q * q * q);
      }
    }

    double side = automatic ? 0 : drift * Math.Sin(u * 2.8 * Math.PI) * Math.Sin(u * Math.PI);
    double lift = automatic ? -Math.Min(25, Math.Min(from.Y - Screen.FromRectangle(from).WorkingArea.Top, to.Y - Screen.FromRectangle(to).WorkingArea.Top)) * Math.Sin(x * Math.PI) : 0;
    return new Rectangle(from.X + (int)Math.Round((to.X - from.X) * x + side), from.Y + (int)Math.Round((to.Y - from.Y) * y + lift), from.Width, from.Height);
  }

  internal int Sprite(long now)
  {
    return 156 + (int)((Math.Max(0, now - begun) / (finish - now < 400 ? 78 : 126)) % 4);
  }
}

internal sealed class MousePlay
{
  double prev, arc;
  long spun, last, still, catchAfter;
  Point rest;
  bool started;
  internal bool Around(Rectangle r, Point p, long now)
  {
    double x = (p.X - r.X) * 192.0 / r.Width - 96, y = (p.Y - r.Y) * 208.0 / r.Height - 102;
    double radius = Math.Sqrt(x * x + y * y);
    double a = Math.Atan2(y, x);
    if (radius < 43 || radius > 260)
    {
      started = false;
      arc = 0;
      return false;
    }

    if (!started || now - spun > 3950 || now - last > 520)
    {
      arc = 0;
      prev = a;
      started = true;
      spun = now;
    }

    double step = Math.Atan2(Math.Sin(a - prev), Math.Cos(a - prev));
    if (Math.Abs(step) < 1.35)
      arc += step;
    prev = a;
    last = now;
    if (Math.Abs(arc) > 10.5 && now - spun >= 360)
    {
      started = false;
      arc = 0;
      return true;
    }

    return false;
  }

  internal bool Reach(Rectangle r, Point p, long now)
  {
    int x = (p.X - r.Left) * 192 / r.Width, y = (p.Y - r.Top) * 208 / r.Height;
    bool front = x >= 43 && x <= 149 && y >= 88 && y <= 147;
    if (!front || Math.Abs(p.X - rest.X) + Math.Abs(p.Y - rest.Y) > 6)
    {
      still = now;
      rest = p;
      return false;
    }

    if (now >= catchAfter && now - still >= 2150)
    {
      catchAfter = now + 38000;
      still = now;
      return true;
    }

    return false;
  }

  internal void Break(long now)
  {
    started = false;
    arc = 0;
    still = now;
  }
}

sealed partial class Gaze
{
  readonly Flight flight = new Flight();
  readonly MousePlay playMouse = new MousePlay();
  long perchedAt = -30000, edgeUntil, handGlowEnd;
  int glowHorn = -1;
  bool CloseToHorn(Rectangle r, Point p, long now)
  {
    float x = (p.X - r.Left) * 192f / r.Width, y = (p.Y - r.Top) * 208f / r.Height;
    bool near = false;
    if (y > 14 && y < 58 && (Math.Abs(x - 63) < 15 || Math.Abs(x - 128) < 15))
    {
      near = true;
      glowHorn = x < 96 ? 0 : 1;
      handGlowEnd = now + 385;
    }

    return near || now < handGlowEnd;
  }

  void RunFlight(Companion.Target t, long now)
  {
    if (!flight.active)
      return;
    if (paused || !flight.Same(t) || Urgent(t) || now < restoreUntil)
    {
      flight.active = false;
      return;
    }

    if (now < flight.finish)
      return;
    StopAt(t, flight.to, now);
  }

  void StopAt(Companion.Target t, Rectangle where, long now)
  {
    flight.active = false;
    if (!flight.Same(t))
      return;
    if (Beyond(where.Location, t.bounds.Location, Slop(t.dpi)))
      CommitMove(t, where, now);
    NoteEdge(where, now);
  }

  void NoteEdge(Rectangle where, long now)
  {
    if (AtEdge(where) && profile.Yes("perch"))
    {
      perchedAt = now;
      edgeUntil = now + 45000;
    }
    else
      edgeUntil = 0;
  }

  bool LetGo(Companion.Target t, Rectangle area, long now)
  {
    if (profile.Yes("glide") && Flight.HighEnough(origin, carried, area) && !Urgent(t))
    {
      var destination = carried;
      destination.Y = area.Bottom - destination.Height;
      flight.Start(t, carried, destination, area, now, false);
      return true;
    }

    NoteEdge(carried, now);
    return false;
  }

  bool Seated(Mode task, Rectangle r, long now)
  {
    return profile.Yes("perch") && now < edgeUntil && now >= perchedAt && !IsDown && !Jumping(now) && !flight.active && !dragon.Active && !card.Visible && task == Mode.None && playing == Mode.None && AtEdge(r);
  }

  void MouseHabits(Rectangle r, Point p, long now, bool allowed)
  {
    if (!allowed || flight.active || life.action != Habit.None || dragging || !profile.Yes("mousePlay"))
    {
      playMouse.Break(now);
      glowHorn = -1;
      handGlowEnd = 0;
      return;
    }

    CloseToHorn(r, p, now);
    if (playMouse.Around(r, p, now))
    {
      life.Play(Habit.Dizzy, now, false, "慢一点，星星在转……");
      return;
    }

    if (playMouse.Reach(r, p, now) && profile.Yes("habits"))
      life.Play(Habit.Catch, now, false);
  }

  ToolStripMenuItem Setting(ToolStripMenuItem menuItem, string label, string key, bool initial)
  {
    var control = new ToolStripMenuItem(label)
    {
      CheckOnClick = true,
      Checked = profile.Yes(key, initial)
    };
    control.CheckedChanged += delegate
    {
      profile.Set(key, control.Checked);
      profile.Flush(true);
    };
    menuItem.DropDownItems.Add(control);
    return control;
  }

  partial void SetupExtraDesktop(ToolStripMenuItem desktop)
  {
    desktop.DropDownItems.Add(new ToolStripSeparator());
    IdleMenu(desktop);
    Setting(desktop, "自主小动作", "habits", true);
    Setting(desktop, "转圈、抓鼠标和龙角微光", "mousePlay", true);
    Setting(desktop, "高处松手滑翔", "glide", true);
    Setting(desktop, "靠边坐下", "perch", true);
    Setting(desktop, "偶尔施法失手", "accident", true);
    ExtraOptions(desktop);
  }

  partial void ExtraOptions(ToolStripMenuItem desktop);
}
