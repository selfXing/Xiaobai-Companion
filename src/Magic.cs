using System;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Saved separately from the original collection and games. No text, input
// timing, key identities, locations, or activity history go to this file.
internal sealed class MagicBook
{
  readonly string file;
  public int mana = 100, affection, energy;
  internal int furniture;
  public bool rhythm = true, gentle = false;
  long saveAt;
  bool dirty;
  public MagicBook(string path)
  {
    file = path;
    try
    {
      if (String.IsNullOrEmpty(file) || !File.Exists(file))
        return;
      var a = File.ReadAllLines(file);
      if ((a.Length != 6 && a.Length != 7) || a[0] != "xiaobai-magic-1")
        return;
      if (a.Length == 7)
        furniture = Limit(a[6], 15);
      mana = Limit(a[1], 100);
      affection = Limit(a[2], 99999);
      energy = Limit(a[3], 10);
      rhythm = a[4] != "0";
      gentle = a[5] == "1";
    }
    catch (Exception)
    {
    }
  }

  static int Limit(string s, int max)
  {
    int i;
    return int.TryParse(s, out i) ? Math.Max(0, Math.Min(max, i)) : 0;
  }

  public int Stars
  {
    get
    {
      return energy / 2;
    }
  }

  public bool Heart
  {
    get
    {
      return energy >= 10;
    }
  }

  public string Bond
  {
    get
    {
      return affection >= 80 ? "永恒伙伴" : affection >= 50 ? "灵魂契约" : affection >= 30 ? "依赖" : affection >= 15 ? "信赖" : affection >= 5 ? "熟悉" : "初遇";
    }
  }

  public string Meter
  {
    get
    {
      return "魔力 " + mana + "/100   ·   好感 " + affection;
    }
  }

  public void Gain(int n)
  {
    if (n <= 0 || mana >= 100)
      return;
    mana = Math.Min(100, mana + n);
    dirty = true;
  }

  public void Stroke()
  {
    affection = Math.Min(99999, affection + 1);
    dirty = true;
    Gain(2);
    Flush(true);
  }

  public bool FeedRhythm()
  {
    if (energy >= 10)
      return false;
    energy++;
    dirty = true;
    return energy == 10;
  }

  public bool UseHeart()
  {
    if (energy < 10)
      return false;
    energy = 0;
    dirty = true;
    Flush(true);
    return true;
  }

  public bool Awaken()
  {
    if (mana < 100)
      return false;
    mana = 0;
    dirty = true;
    Flush(true);
    return true;
  }

  internal bool Own(int k)
  {
    return k >= 0 && k < 4 && (furniture & (1 << k)) != 0;
  }

  internal bool Buy(int k)
  {
    if (k < 0 || k >= 4 || Own(k) || mana < NestArt.prices[k])
      return false;
    int previous = mana, before = furniture;
    bool unsaved = dirty;
    mana -= NestArt.prices[k];
    furniture |= 1 << k;
    dirty = true;
    // The charged amount and ownership bits share a single atomic replace.
    // A failed write leaves both the balance and inventory unchanged.
    if (!String.IsNullOrEmpty(file))
    {
      Flush(true);
      if (dirty)
      {
        mana = previous;
        furniture = before;
        dirty = unsaved;
        return false;
      }
    }

    return true;
  }

  public void SaveOptions()
  {
    dirty = true;
    Flush(true);
  }

  public void Flush(bool force = false)
  {
    long now = Companion.time.ElapsedMilliseconds;
    if (!dirty || String.IsNullOrEmpty(file) || (!force && now < saveAt))
      return;
    saveAt = now + 3000;
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(file));
      var temp = file + ".tmp";
      var rows = new[]
      {
        "xiaobai-magic-1",
        mana.ToString(),
        affection.ToString(),
        energy.ToString(),
        rhythm ? "1" : "0",
        gentle ? "1" : "0"
      };
      if (furniture != 0)
      {
        Array.Resize(ref rows, 7);
        rows[6] = furniture.ToString(CultureInfo.InvariantCulture);
      }

      File.WriteAllLines(temp, rows);
      if (File.Exists(file))
        File.Replace(temp, file, null);
      else
        File.Move(temp, file);
      dirty = false;
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
  }
}

// GetLastInputInfo gives one timestamp for the whole session, with no
// key codes and no access to the user's applications or typed characters.
internal sealed class Rhythm
{
  [StructLayout(LayoutKind.Sequential)]
  struct InputTime
  {
    public uint size, stamp;
  }

  [DllImport("user32.dll")]
  static extern bool GetLastInputInfo(ref InputTime info);
  uint last;
  Point pos;
  bool initialized;
  long blocked, tick = -5000;
  int run;
  internal bool Sample(Point p, bool clicking, long now)
  {
    InputTime info = new InputTime
    {
      size = 8
    };
    if (!GetLastInputInfo(ref info))
      return false;
    return Observe(info.stamp, p, clicking, now);
  }

  internal void Reset()
  {
    initialized = false;
    run = 0;
    tick = -5000;
  }

  internal bool Observe(uint stamp, Point p, bool clicking, long now)
  {
    if (!initialized || p != pos || clicking)
    {
      initialized = true;
      pos = p;
      last = stamp;
      blocked = now + 175;
      run = 0;
      return false;
    }

    if (stamp == last)
      return false;
    last = stamp;
    if (now < blocked || now - tick < 98)
      return false;
    if (now - tick > 650)
      run = 0;
    tick = now;
    if (run < 4)
      run++;
    return run >= 3;
  }
}

internal enum Spell
{
  None,
  Spark,
  Breath,
  Sneeze,
  Guard,
  Comets,
  Warp,
  Awaken,
  Tail,
  Cuddle,
  Demo,
  Stretch,
  Ink,
  Shower,
  Twins,
  Frost,
  Fizzle,
  Ascend,
  Trial,
  Nova
}

internal sealed partial class Dragon
{
  internal readonly MagicBook book;
  internal readonly Rhythm rhythm = new Rhythm();
  internal Spell spell;
  internal long began, end, charging = -1, now, stamp, recall = -1, lastBeat = -8000, bonusAt = -8000, petAt = -9000;
  internal long warpAt;
  internal bool left, bonus, warped, working, rhythmOnly, soft, poweredByMana;
  internal int beats, strength, horn = -1;
  internal float reach, aim, petSide, power = 1;
  internal PointF orbit, impact;
  readonly PointF[] trail = new PointF[17];
  int tailIndex;
  internal PointF Trail(int k)
  {
    var pt = trail[(tailIndex + 17 - k) % 17];
    return new PointF(Cap((pt.X - orbit.X) * 192 / box.Width, -34, 34), Cap((pt.Y - orbit.Y) * 208 / box.Height, -34, 34));
  }

  internal Point destination;
  internal Rectangle box, desktop;
  internal float age
  {
    get
    {
      return (now - began) * .001f;
    }
  }

  internal float remaining
  {
    get
    {
      return Math.Max(0, (end - now) * .001f);
    }
  }

  internal bool Casting
  {
    get
    {
      return spell != Spell.None;
    }
  }

  internal bool KeyGlow
  {
    get
    {
      return now >= lastBeat && now - lastBeat < 1450;
    }
  }

  internal bool RhythmScene
  {
    get
    {
      return now >= lastBeat && now - lastBeat < 2650;
    }
  }

  internal bool Active
  {
    get
    {
      return Casting || charging >= 0 || RhythmScene;
    }
  }

  internal float progress
  {
    get
    {
      return charging >= 0 ? Math.Max(0, Math.Min(1, (now - charging) / 1300f)) : 0;
    }
  }

  internal static readonly string[] Titles =
  {
    "",
    "紫焰火球",
    "紫焰龙息",
    "龙焰喷嚏",
    "龙鳞守护",
    "星轨追光",
    "魔法传送",
    "龙族觉醒",
    "逗逗尾巴",
    "摸摸头",
    "打字合拍",
    "伸个懒腰",
    "龙焰绘画",
    "星空降临",
    "分身魔法",
    "冰晶龙息",
    "魔法失控",
    "龙族变身",
    "变身预览",
    "契约星阵"
  };
  internal string Title
  {
    get
    {
      return charging >= 0 ? "蓄力中" : Casting ? (bonus ? "爱心紫焰" : Titles[(int)spell]) : (KeyGlow ? "打字合拍" : "");
    }
  }

  internal Dragon(MagicBook b)
  {
    book = b;
  }

  internal static Spell FireFor(long ms)
  {
    return ms >= 2300 ? Spell.Sneeze : ms >= 450 ? Spell.Breath : Spell.Spark;
  }

  internal static float Cap(float v, float lo = 0, float hi = 1)
  {
    return Math.Max(lo, Math.Min(hi, v));
  }

  internal static float Ease(float v)
  {
    v = Cap(v);
    return v * v * (3 - 2 * v);
  }

  internal void Stop()
  {
    fumble = -1;
    inkCount = 0;
    spell = Spell.None;
    charging = -1;
    bonus = false;
    warped = false;
    recall = -1;
    end = 0;
  }

  internal void Reset()
  {
    Stop();
    rhythm.Reset();
    beats = 0;
    lastBeat = bonusAt = -8000;
    strength = 0;
    BreakTouch();
    priorTick = -1;
  }

  internal bool Cast(Spell which, long clock, Rectangle actor, Rectangle area, Point mouse)
  {
    if (which == Spell.Nova && book.affection < 50 || which == Spell.Ascend && book.affection < 80)
      return false;
    if ((which == Spell.Awaken || which == Spell.Ascend) && !book.Awaken())
      return false;
    Stop();
    rhythm.Reset();
    BreakTouch();
    now = began = clock;
    box = actor;
    desktop = area;
    spell = which;
    beats = 0;
    strength = 0;
    lastBeat = bonusAt = -8000;
    float sx = actor.Width / 192f, sy = actor.Height / 208f;
    int l = actor.X + actor.Width / 2 - area.Left, r = area.Right - actor.X - actor.Width / 2;
    left = mouse.X < actor.Left + actor.Width / 2;
    if ((left ? l : r) < sx * 205)
      left = l > r;
    reach = Math.Max(100, Math.Min(335, (left ? l : r) / sx - 46));
    float dy = (mouse.Y - actor.Top) / sy - 101;
    aim = Cap(dy * .34f, -Math.Min(52, Math.Max(0, (actor.Top - area.Top) / sy + 43)), Math.Min(52, Math.Max(0, (area.Bottom - actor.Bottom) / sy + 44)));
    petSide = left ? -1 : 1;
    poweredByMana = book.mana >= 50;
    power = 1;
    bonus = (which == Spell.Spark || which == Spell.Breath) && book.UseHeart();
    int length = 0;
    switch (which)
    {
      case Spell.Spark:
        length = bonus ? 2730 : 1560;
        break;
      case Spell.Breath:
        length = bonus ? 3780 : 2700;
        break;
      case Spell.Sneeze:
        length = 2460;
        break;
      case Spell.Guard:
        length = 8500;
        stamp = clock + 360;
        impact = new PointF(158, 54);
        break;
      case Spell.Comets:
        length = 9000;
        orbit = new PointF(actor.Left + actor.Width * .5f, actor.Top + actor.Height * .62f);
        for (int i = 0; i < trail.Length; i++)
          trail[i] = orbit;
        break;
      case Spell.Warp:
        length = 3200;
        warpAt = clock + 2170;
        destination = Landing(actor, area, mouse);
        break;
      case Spell.Awaken:
        length = 9500;
        break;
      case Spell.Tail:
        length = 1840;
        break;
      case Spell.Cuddle:
        length = 2420;
        break;
      case Spell.Demo:
        length = 5300;
        demoAt = 0;
        break;
      case Spell.Stretch:
        length = 3150;
        break;
      case Spell.Ink:
        length = 11400;
        break;
      case Spell.Shower:
        length = 8600;
        break;
      case Spell.Twins:
        length = 10300;
        break;
      case Spell.Frost:
        length = 3580;
        break;
      case Spell.Fizzle:
        length = 3040;
        break;
      case Spell.Ascend:
        length = 21900;
        break;
      case Spell.Trial:
        length = 7350;
        break;
      case Spell.Nova:
        length = 9300;
        break;
    }

    end = now + length;
    return true;
  }

  internal void ScaleFire(long held)
  {
    if (spell != Spell.Breath)
      return;
    power = .36f + .64f * Ease((held - 450) / 1110f);
    reach *= .68f + .32f * power;
  }

  internal static Point Landing(Rectangle r, Rectangle area, Point p)
  {
    int gap = Math.Max(10, r.Width / 12);
    int x = p.X + r.Width + gap <= area.Right ? p.X + gap : p.X - gap - r.Width;
    return new Point(Math.Max(area.Left, Math.Min(x, area.Right - r.Width)), Math.Max(area.Top, Math.Min(p.Y - r.Height / 2, area.Bottom - r.Height)));
  }

  internal bool Tap(Point p, Rectangle r, long clock)
  {
    if (spell == Spell.Guard)
    {
      stamp = clock;
      impact = new PointF((p.X - r.X) * 192f / r.Width, (p.Y - r.Y) * 208f / r.Height);
      return true;
    }

    if (spell == Spell.Comets)
    {
      if (recall < 0)
      {
        recall = clock;
        end = clock + 1620;
      }

      return true;
    }

    if (spell == Spell.Warp)
    {
      Stop();
      return true;
    }

    if (Casting)
      Stop();
    return false;
  }

  internal void Affection(long clock)
  {
    if (clock - petAt > 5800)
      streak = 0;
    petAt = clock;
    streak++;
    book.Stroke();
  }

  internal int streak;
  internal bool Nuzzle
  {
    get
    {
      return streak >= 2 || book.affection >= 5;
    }
  }

  internal void Beat(long clock, bool real)
  {
    if (clock - lastBeat > 1230)
    {
      beats = 0;
      strength = 0;
    }

    long gap = clock - lastBeat;
    strength = gap < 285 ? Math.Min(7, strength + 1) : Math.Max(1, strength - 1);
    beats++;
    lastBeat = clock;
    if (!real)
      return;
    if (beats >= 12 && beats % 12 == 0)
      comboAt = clock;
    if (book.FeedRhythm())
      bonusAt = clock;
    if (clock >= nextTypingMana)
    {
      book.Gain(2);
      nextTypingMana = clock + 2400;
    }
  }

  int demoAt;
  static readonly int[] demoRhythm =
  {
    20,
    340,
    630,
    922,
    1160,
    1390,
    1570,
    1740,
    1890,
    2040,
    2190,
    2310,
    2430,
    2540,
    2660,
    2780
  };
  long nextTypingMana;
  internal void Step(long clock, Point mouse, Rectangle actor, Rectangle area, bool busy)
  {
    long dt = Math.Min(65, Math.Max(0, clock - now));
    now = clock;
    working = busy;
    box = actor;
    desktop = area;
    if (spell != Spell.None && clock >= end)
      Stop();
    if (spell == Spell.Warp && clock - began < 1830)
      destination = Landing(actor, Screen.FromPoint(mouse).WorkingArea, mouse);
    if ((spell == Spell.Spark || spell == Spell.Breath) && age < (spell == Spell.Spark ? .22f : 1.67f))
    {
      float ty = (mouse.Y - actor.Top) * 208f / actor.Height - 100;
      float target = Cap(ty * .51f, -52, 52);
      aim += (target - aim) * (1 - (float)Math.Exp(-dt * .009));
    }

    if (spell == Spell.Comets)
    {
      if (recall < 0 && end - clock <= 1620)
        recall = clock;
      float blend = recall < 0 ? 0 : Ease((clock - recall) / 790f);
      float follow = 1 - (float)Math.Exp(-dt / 96.0);
      var goal = new PointF(mouse.X + (actor.X + actor.Width * .5f - mouse.X) * blend, mouse.Y + (actor.Y + actor.Height * .63f - mouse.Y) * blend);
      orbit.X += (goal.X - orbit.X) * follow;
      orbit.Y += (goal.Y - orbit.Y) * follow;
      if (blend >= 1)
        orbit = goal;
      if (dt > 0)
      {
        tailIndex = (tailIndex + 1) % trail.Length;
        trail[tailIndex] = orbit;
      }
    }

    if (spell == Spell.Demo)
      while (demoAt < demoRhythm.Length && clock - began >= demoRhythm[demoAt])
        Beat(began + demoRhythm[demoAt++], false);
    if (spell == Spell.Ink)
      TrailFire(mouse, actor, dt);
    soft = book.gentle;
    rhythmOnly = busy && spell == Spell.None;
  }

  internal byte Opacity()
  {
    if (Changing)
      return (byte)(255 * Ease(Math.Abs(Math.Min(age, remaining) - .72f) / .19f));
    if (spell != Spell.Warp)
      return 255;
    float t = age;
    return (byte)(255 * (1 - Ease((t - 1.82f) / .33f) + Ease((t - 2.26f) / .41f)));
  }

  internal int Pose(int normal)
  {
    float t = age;
    if (Fumbled)
      return AshPose();
    if (Changing)
      return AscendedPose();
    switch (spell)
    {
      case Spell.Ink:
      case Spell.Frost:
        return left ? (aim > 33 ? 11 : aim < -33 ? 13 : 12) : (aim > 33 ? 5 : aim < -33 ? 3 : 4);
      case Spell.Shower:
        return (int)(age * 2.6f) % 4 + 60;
      case Spell.Twins:
        return 52 + (int)(age * 1.94f) % 4;
      case Spell.Nova:
        return 156 + (int)(age * 4) % 4;
      case Spell.Spark:
      case Spell.Breath:
        if (t < .11)
          return 66;
        if (bonus && remaining < 1.18f)
          return remaining > .52f ? 53 : 54;
        return left ? (aim > 33 ? 11 : aim < -33 ? 13 : 12) : (aim > 33 ? 5 : aim < -33 ? 3 : 4);
      case Spell.Sneeze:
        return t < .45 ? 1 : t < .72 ? 66 : t < 1.14 ? 54 : t < 1.62 ? 53 : 52;
      case Spell.Guard:
        return now >= stamp && now - stamp < 151 ? 66 : 44;
      case Spell.Comets:
        return recall >= 0 && now - recall > 730 ? 62 : 60 + (int)(t * 2) % 2;
      case Spell.Warp:
        return t < 1.73 ? 61 : t < 2.3 ? 63 : t < 2.8 ? 62 : 55;
      case Spell.Awaken:
        return t < .41 ? 66 : t < .85 ? 44 : remaining < .48f ? 55 : 112;
      case Spell.Tail:
        return 113 + (int)Math.Round(4 * Ease(Math.Min(t / .32f, remaining / .49f)));
      case Spell.Cuddle:
        if (Nuzzle && t >= .79 && t < 1.86)
          return 122 + (int)Math.Round(petSide * 4 * Math.Sin((t - .79) * Math.PI * 2 / 1.07));
        return t < .36 ? 52 : t < .79 ? 53 : t < 1.86 ? 54 : 55;
      case Spell.Stretch:
        return t < .35 ? 44 : t < 1.64 ? 46 : t < 2.28 ? 45 : 47;
    }

    if (charging >= 0)
      return progress < .5f ? 64 : 66;
    if ((!working || spell == Spell.Demo) && RhythmScene)
    {
      var lag = now - lastBeat;
      if (lag < 1240)
        return 20 + (lag < 116 ? (beats % 2 == 1 ? 1 : 3) : (beats % 2 == 1 ? 2 : 0));
      if (lag < 1670)
        return 2;
      if (beats >= 9 && lag < 2370)
        return 62;
      if (lag < 2350)
        return 53;
    }

    return normal;
  }

  int headLength, turns, lastDir;
  bool tailInside;
  long lastMove, priorTick = -1, tailAt = -4000, lastWork, workTime, restTime;
  int lastCompleted = System.Threading.Interlocked.CompareExchange(ref Activity.finishes, 0, 0);
  Point lastLocal;
  internal bool RestDue
  {
    get
    {
      return restTime >= 1800000;
    }
  }

  internal void Rested()
  {
    restTime = 0;
  }

  internal void Work(long clock, bool busy, bool enabled)
  {
    int count = System.Threading.Interlocked.CompareExchange(ref Activity.finishes, 0, 0);
    if (enabled && count > lastCompleted)
      book.Gain(12 * Math.Min(9, count - lastCompleted));
    lastCompleted = count;
    long step = priorTick < 0 ? 0 : Math.Min(250, Math.Max(0, clock - priorTick));
    priorTick = clock;
    if (clock - lastWork > 600000)
      restTime = 0;
    if (busy || clock - lastBeat <= 1200 && spell == Spell.None)
    {
      lastWork = clock;
      restTime += step;
      if (busy)
      {
        workTime += step;
        if (workTime >= 60000)
        {
          book.Gain(2);
          workTime -= 60000;
        }
      }
    }

    book.Flush();
  }

  internal void BreakTouch()
  {
    headLength = turns = lastDir = 0;
    tailInside = false;
    lastMove = 0;
  }

  internal Spell Touch(Point local, long clock)
  {
    int x = local.X, y = local.Y;
    bool tail = x >= 126 && x < 152 && y >= 149 && y < 193;
    bool head = x >= 56 && x < 136 && y >= 43 && y <= 82;
    bool fresh = lastMove == 0 || clock - lastMove > 750;
    int dx = x - lastLocal.X;
    if (!fresh && local == lastLocal)
      return Spell.None;
    bool brush = tail && !tailInside && clock - tailAt >= 3500;
    tailInside = tail;
    if (!head || fresh)
    {
      headLength = turns = lastDir = 0;
    }
    else if (Math.Abs(dx) >= 2 && Math.Abs(dx) <= 42)
    {
      int sign = Math.Sign(dx);
      if (lastDir != 0 && lastDir != sign && headLength > 10 * (turns + 1))
        turns++;
      headLength += Math.Abs(dx);
      lastDir = sign;
    }

    lastMove = clock;
    lastLocal = local;
    if (brush)
    {
      tailAt = clock;
      return Spell.Tail;
    }

    if (headLength >= 42 && turns >= 2 && clock - petAt > 2550)
    {
      BreakTouch();
      return Spell.Cuddle;
    }

    return Spell.None;
  }
}
