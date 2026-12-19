using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

internal sealed class IdleMotion
{
  readonly Random pulse;
  long next = -1, begin = -1, last = -1;
  int duration;
  int rhythm = -1;
  internal IdleMotion() : this(new Random())
  {
  }

  internal IdleMotion(Random rng)
  {
    pulse = rng;
  }

  int Wait(int tempo)
  {
    return tempo == 2 ? pulse.Next(6900, 11201) : pulse.Next(4350, 7901);
  }

  internal void Rest()
  {
    next = begin = last = -1;
  }

  internal int Frame(long now, int tempo)
  {
    if (tempo == 0)
    {
      long k = now % 3000;
      return 64 + (k < 2180 ? 0 : k < 2290 ? 1 : k < 2400 ? 2 : k < 2540 ? 3 : k < 2680 ? 4 : 5);
    }

    if (tempo != rhythm || last < 0 || now < last || now - last > 430)
    {
      next = now + Wait(tempo);
      begin = -1;
      rhythm = tempo;
    }

    last = now;
    if (begin < 0 && now >= next)
    {
      begin = now;
      duration = pulse.Next(3) == 0 ? pulse.Next(560, 716) : pulse.Next(394, 550);
      next = now + duration + Wait(tempo);
    }

    if (begin >= 0)
    {
      double t = (now - begin) / (double)duration;
      if (t < .22)
        return 65;
      if (t < .49)
        return 66;
      if (t < .72)
        return 67;
      if (t < .87)
        return 68;
      if (t < 1)
        return 69;
      begin = -1;
    }

    return 64;
  }

  internal static int Nap(long elapsed, int tempo)
  {
    long t = Math.Max(0, elapsed);
    if (tempo == 0)
    {
      long u = t % 4400;
      return 48 + (u < 860 ? 0 : u < 1740 ? 1 : u < 3570 ? 2 : 3);
    }

    return Gaze.Frame(Mode.Sleep, tempo == 1 ? t : t * 7 / 10);
  }

  internal static int Swing(long elapsed, int tempo)
  {
    if (tempo == 0)
      return 152 + (int)(Math.Max(0, elapsed) / 410 % 4);
    long t = Math.Max(0, elapsed) % (tempo == 2 ? 3450 : 2590);
    double u = t / (tempo == 2 ? 3450.0 : 2590.0);
    // Linger at the ends, pass the center more quickly.
    return 152 + (u < .31 ? 0 : u < .50 ? 1 : u < .81 ? 2 : 3);
  }
}

internal sealed partial class Character
{
  internal int Tempo
  {
    get
    {
      return save.Num("tempo", 1, 0, 2);
    }
  }

  internal int IdleGap()
  {
    return Tempo == 0 ? rng.Next(23000, 57000) : Tempo == 2 ? rng.Next(85000, 145001) : rng.Next(48000, 98001);
  }

  internal int Length(Habit h, bool direct)
  {
    int len = lengths[(int)h];
    if (direct || Tempo == 0 || h == Habit.Dizzy || h == Habit.Ash)
      return len;
    double factor = h == Habit.Catch || h == Habit.Pout ? 1.18 : h == Habit.Doze || h == Habit.Perch ? 1.6 : 1.42;
    return (int)(len * factor * (Tempo == 2 ? 1.18 : 1.0));
  }
}

sealed partial class Gaze
{
  readonly IdleMotion restful = new IdleMotion();
  long gazeLast = -3000;
  int proposed = -1;
  long proposalTime;
  int IdleFrame(long now)
  {
    return restful.Frame(now, life.Tempo);
  }

  void GentleGaze(Rectangle r, Point mouse, long now)
  {
    if (r.Contains(mouse))
    {
      gazeLast = now;
      proposed = lastLook;
      return;
    }

    int next = Companion.Look(r, mouse, lastLook, radius);
    if (next >= 0)
      gazeLast = now;
    if (life.Tempo == 0)
    {
      lastLook = next;
      return;
    }

    if (next < 0)
    {
      if (now - gazeLast > 235 || gazeLast > now)
      {
        lastLook = proposed = -1;
      }

      return;
    }

    if (proposed != next)
    {
      proposed = next;
      proposalTime = now;
    }

    int distance = Math.Abs(next - lastLook);
    // A first deliberate movement responds immediately. Ignore tiny jumps
    // across a sector edge until the pointer has settled for a few frames.
    if (lastLook < 0 || distance == 0 || Math.Min(distance, 16 - distance) > 1 || now - proposalTime >= 82)
      lastLook = next;
  }

  void IdleMenu(ToolStripMenuItem desktop)
  {
    var sub = new ToolStripMenuItem("待机节奏");
    int k = 0;
    foreach (string title in new[]
    {
      "原速",
      "舒缓",
      "悠闲"
    }

    )
    {
      int i = k++;
      var button = new ToolStripMenuItem(title)
      {
        Checked = life.Tempo == i
      };
      button.Click += delegate
      {
        profile.Set("tempo", i);
        profile.Flush(true);
        foreach (ToolStripMenuItem item in sub.DropDownItems)
          item.Checked = item == button;
        restful.Rest();
        life.nextIdle = Companion.time.ElapsedMilliseconds + life.IdleGap();
      };
      sub.DropDownItems.Add(button);
    }

    desktop.DropDownItems.Add(sub);
  }
}
