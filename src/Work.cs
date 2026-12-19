using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class Gaze
{
  long nextScreen, firstPress, stepAwayUntil = 12000, lastFriendlyFlight = -600000, greetAfter = 17000;
  bool immersed;
  int nearPress;
  int seenMajor = System.Threading.Interlocked.CompareExchange(ref Activity.major, 0, 0);
  long lastBestBeat = -1;
  ToolStripMenuItem DismissWhenFull;
  partial void ExtraOptions(ToolStripMenuItem desktop)
  {
    DismissWhenFull = Setting(desktop, "全屏时自动隐藏", "immersive", true);
    DismissWhenFull.CheckedChanged += delegate
    {
      nextScreen = 0;
    };
    Setting(desktop, "附近频繁操作时让开", "avoid", true);
    Setting(desktop, "信赖后偶尔飞近", "approach", true);
    Setting(desktop, "长任务完成时放烟花", "fireworks", true);
  }

  bool Cinematic(Companion.Target t, long now, Point p)
  {
    if (now >= nextScreen)
    {
      nextScreen = now + 460;
      immersed = profile.Yes("immersive") && CoveredByFullscreen(t.bounds);
    }

    if (!immersed || paused || t.editing || now < restoreUntil || IsDown)
      return false;
    if (!t.solo && !mask.Apply(t, true, true, !Urgent(t), false))
    {
      Clear();
      return true;
    }

    if (Visible || card.Active)
    {
      life.Clear();
      CancelSpells();
      ResetPointer();
      speech.HideLine();
      HideActor();
      card.Reset();
    }

    life.prev = -1;
    timer.Interval = 180;
    return true;
  }

  void Attend(Companion.Target t, long now, Point p, bool down, bool first)
  {
    if (paused || t.editing || now < restoreUntil)
    {
      life.prev = -1;
      return;
    }

    int recent = System.Threading.Interlocked.CompareExchange(ref Activity.major, 0, 0);
    if (recent != seenMajor)
    {
      seenMajor = recent;
      if (Activity.enabled && profile.Yes("fireworks") && !Urgent(t) && !flight.active && card.focusEnd <= now && card.snooze <= now && !dragon.Casting && !card.Active && Quiet.Available())
      {
        dragon.celebrate = now;
        life.Set(Feeling.Proud, now, 54000);
      }
    }

    if (dragon.lastBeat > lastBestBeat && dragon.spell == Spell.None)
    {
      if (dragon.beats > profile.Num("best"))
        profile.Set("best", dragon.beats);
      lastBestBeat = dragon.lastBeat;
    }

    if (InsideDialog || flight.active || IsDown || dragging || Jumping(now) || now < settleUntil || menu.Visible || card.Visible || card.focusEnd > now || card.snooze > now || dragon.Active || Urgent(t) || previewEnd > now)
      return;
    var r = t.bounds;
    if (profile.Yes("avoid") && now >= stepAwayUntil && first && down && Rectangle.Inflate(r, r.Width / 3, r.Height / 4).Contains(p) && WindowFromPoint(p) != Handle)
    {
      if (now - firstPress > 6700)
      {
        nearPress = 0;
        firstPress = now;
      }

      nearPress++;
    }

    if (nearPress >= 4 && !down && now - firstPress <= 7200 && now >= stepAwayUntil)
    {
      nearPress = 0;
      var a = Screen.FromRectangle(r).WorkingArea;
      var dest = AwayFrom(r, a, p);
      stepAwayUntil = now + 155000;
      if (dest != r)
      {
        life.Clear();
        speech.HideLine();
        flight.Start(t, r, dest, a, now, true);
      }
    }

    if (!CanBePlayful(now) || down || t.status == Mode.Think || playing != Mode.None || life.action != Habit.None || (Activity.enabled && Activity.current != Mode.None))
      return;
    if (now >= greetAfter && now >= life.nextIdle - 1500 && now > lastFriendlyFlight + 420000 && life.Rank >= 2 && profile.Yes("approach") && profile.Yes("habits") && now - life.lastPlay > 240000 && life.rng.Next(140) == 0 && Quiet.Available())
    {
      greetAfter = now + 300000;
      var area = Screen.FromRectangle(r).WorkingArea;
      if (!area.Contains(p) || Rectangle.Inflate(r, r.Width, r.Height).Contains(p))
        return;
      var dest = Dragon.Landing(r, area, p);
      int s = dest.X > p.X ? 1 : -1;
      var target = Bound(new Rectangle(dest.X + s * r.Width / 3, dest.Y, r.Width, r.Height), area);
      if (Rectangle.Inflate(target, 22, 22).Contains(p))
        return;
      life.Clear();
      lastFriendlyFlight = now;
      flight.Start(t, r, target, area, now, true);
    }
  }

  internal static Rectangle AwayFrom(Rectangle r, Rectangle area, Point p)
  {
    float score = 0;
    Rectangle best = r;
    foreach (int i in new[]
    {
      1,
      -1,
      2,
      -2
    }

    )
    {
      int side = Math.Sign(i);
      var test = Bound(new Rectangle(r.Left + (Math.Abs(i) == 1 ? side * (r.Width + 27) : 0), r.Top + (Math.Abs(i) == 2 ? side * (r.Height + 28) : 0), r.Width, r.Height), area);
      if (test == r || Rectangle.Inflate(test, 28, 28).Contains(p))
        continue;
      float w = Math.Abs(test.Left + r.Width / 2 - p.X) + Math.Abs(test.Top + r.Height / 2 - p.Y);
      if (w > score)
      {
        score = w;
        best = test;
      }
    }

    return best;
  }
}

internal sealed partial class Dragon
{
  internal long celebrate = -8000, comboAt = -8000;
  internal bool Festive(long t)
  {
    return t >= celebrate && t - celebrate < 2840;
  }
}

internal static partial class Arcana
{
  static void Victory(Graphics g, Dragon d)
  {
    float elapsed = (d.now - d.celebrate) * .001f;
    for (int i = 0; i < (d.soft ? 2 : 4); i++)
    {
      float t = elapsed - .44f * i;
      float side = i % 2 == 0 ? -1 : 1, x = 96 + side * (103 + 21 * Seed(i + 8)), y = 22 + Seed(i + 91) * 61;
      Color c = i == 0 ? Gold : i == 1 ? Orchid : i == 2 ? Aqua : Pink;
      if (t >= 0 && t < .33f)
      {
        float v = t / .33f;
        Line(g, x - side * 9, y + 118 * (1 - v) + 33, x, y + 118 * (1 - v), 1.85f, c, .7f);
        Gem(g, x, y + 118 * (1 - v), 5, c, 1, t);
      }

      Burst(g, x, y, (t - .33f) / 1.1f, 52, d.soft ? 8 : 23, c, i == 3);
    }
  }

  static void Streak(Graphics g, Dragon d)
  {
    if (d.soft || !d.KeyGlow || d.beats < 12)
      return;
    float t = (d.now - d.comboAt) * .001f, k = E(1 - (d.now - d.lastBeat) / 1070f);
    if (t >= 0 && t < 1)
    {
      for (int i = 0; i < 2; i++)
      {
        float x = i == 0 ? 61 : 130;
        if (d.rhythmOnly)
          Gem(g, x, 27 - 11 * t, 5, Gold, k * (1 - t), t * 4);
        else
          Burst(g, x, 33, t, 23, 7, Gold);
      }
    }

    if (!d.rhythmOnly)
      for (int i = 0; i < 3; i++)
      {
        float y = 159 - i * 6;
        Line(g, 38, y, 27 - 4 * i, y - 4, 1.75f, Lilac, k);
        Line(g, 154, y, 165 + 4 * i, y - 4, 1.75f, Lilac, k);
      }
  }
}
