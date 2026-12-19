using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Globalization;

internal enum Feeling
{
  Easy,
  Happy,
  Bored,
  Sleepy,
  Shy,
  Proud,
  Hurt,
  Sulking
}

internal enum Habit
{
  None,
  Groom,
  Comb,
  Yawn,
  Pout,
  Peek,
  Catch,
  Ash,
  Flap,
  Perch,
  Dizzy,
  Greet,
  Doze,
  Look,
  Stretch,
  Ask,
  Wave
}

internal sealed partial class Character
{
  internal readonly Profile save;
  internal readonly MagicBook magic;
  internal readonly Random rng = new Random();
  internal static readonly string[] feelings =
  {
    "自在",
    "开心",
    "无聊",
    "困倦",
    "害羞",
    "得意",
    "委屈",
    "闹别扭"
  };
  internal static readonly string[] acts =
  {
    "",
    "理理头发",
    "梳梳尾巴",
    "打个哈欠",
    "护住尾巴",
    "悄悄探头",
    "抓住鼠标",
    "弄得灰扑扑",
    "扇扇翅膀",
    "坐着晃腿",
    "晕乎乎",
    "早安",
    "抱尾入眠",
    "偷偷看你",
    "伸个懒腰",
    "想要摸摸",
    "朝你挥手"
  };
  internal static readonly string[] ranks =
  {
    "初遇",
    "熟悉",
    "信赖",
    "依赖",
    "灵魂契约",
    "永恒伙伴"
  };
  internal static readonly int[] ranksAt =
  {
    0,
    5,
    15,
    30,
    50,
    80
  };
  internal static readonly int[] lengths =
  {
    0,
    3250,
    4180,
    3620,
    3810,
    3100,
    2150,
    2980,
    2770,
    12200,
    3060,
    3150,
    5400,
    2900,
    2920,
    4900,
    2890
  };
  internal Habit action;
  internal Feeling feeling;
  internal long began, until, lastPlay, nextIdle, feelUntil, nextReach, nextLine, lastTail = -20000;
  internal long total, sessionStart, prev = -1;
  internal int tailCount, level;
  internal bool manual;
  internal string line = "";
  internal int lineId;
  internal bool muted;
  internal string Mood
  {
    get
    {
      return feelings[(int)feeling];
    }
  }

  internal string Call
  {
    get
    {
      string s = save.Get("call", "你");
      return String.IsNullOrWhiteSpace(s) ? "你" : s;
    }
  }

  internal int Rank
  {
    get
    {
      int k = 0;
      while (k < 5 && magic.affection >= ranksAt[k + 1])
        k++;
      return k;
    }
  }

  internal string RankName
  {
    get
    {
      return ranks[Rank];
    }
  }

  internal string Name
  {
    get
    {
      return acts[(int)action];
    }
  }

  internal static string Duration(long seconds)
  {
    if (seconds < 60)
      return seconds + " 秒";
    return (seconds < 3600 ? "" : seconds / 3600 + " 小时 ") + (seconds % 3600) / 60 + " 分钟";
  }

  internal Character(Profile profile, MagicBook b, long now)
  {
    save = profile;
    magic = b;
    lastPlay = now;
    nextIdle = now + (Tempo == 0 ? 15000 : Tempo == 1 ? 35500 : 56000);
    sessionStart = now;
    nextReach = now + 12000;
    nextLine = now + 50000;
    total = profile.Num("total", 0, 0, Int32.MaxValue);
    string date = DateTime.Now.ToString("yyyy-MM-dd");
    if (save.Get("since") == "")
      save.Set("since", date);
    if (save.Get("activeDay") != date)
    {
      save.Set("activeDay", date);
      save.Set("days", save.Num("days") + 1);
    }

    level = Rank;
  }

  long calendarNext;
  internal void Clock(long now)
  {
    if (now >= calendarNext)
    {
      string today = DateTime.Now.ToString("yyyy-MM-dd");
      if (save.Get("activeDay") != today)
      {
        save.Set("days", save.Num("days") + 1);
        save.Set("activeDay", today);
      }

      calendarNext = now + 30000;
    }

    if (prev >= 0 && now > prev)
    {
      long dt = now - prev;
      if (dt < 2200)
      {
        secondsRemainder += dt;
        total += secondsRemainder / 1000;
        secondsRemainder %= 1000;
      }

      if (total != saved && total - saved >= 15)
      {
        save.Set("total", total);
        saved = total;
      }
    }

    prev = now;
    if (level != Rank)
    {
      level = Rank;
      Set(Feeling.Proud, now, 65000);
    }

    if (feelUntil <= now)
    {
      int hour = DateTime.Now.Hour;
      feeling = hour >= 23 || hour < 6 ? Feeling.Sleepy : now - lastPlay >= 220000 ? Feeling.Bored : Feeling.Easy;
    }

    if (now >= until)
      Clear();
  }

  long secondsRemainder, saved;
  internal void Close()
  {
    save.Set("total", total);
    save.Flush(true);
  }

  internal void Set(Feeling f, long now, int ms)
  {
    feeling = f;
    feelUntil = now + ms;
  }

  internal void Notice(string key, long now)
  {
    lastPlay = now;
    Together(DateTime.Now);
    save.Set("used." + key, save.Num("used." + key) + 1);
    if (key == "摸摸头" || key == "轻抚头发")
    {
      tailCount = 0;
      Set(magic.affection >= 5 ? Feeling.Happy : Feeling.Shy, now, 48000);
    }
    else if (key == "逗逗尾巴")
    {
      tailCount = now - lastTail < 16000 ? tailCount + 1 : 1;
      lastTail = now;
      Set(tailCount >= 3 ? Feeling.Sulking : tailCount == 2 ? Feeling.Hurt : Feeling.Shy, now, 23500);
    }
    else
      Set(key == "龙族觉醒" || key == "龙族变身" ? Feeling.Proud : Feeling.Happy, now, 37000);
    nextIdle = now + (Tempo == 0 ? rng.Next(17000, 36001) : IdleGap());
  }

  internal void Clear()
  {
    action = Habit.None;
    line = "";
    until = 0;
    manual = false;
    muted = false;
  }

  internal void Play(Habit habit, long now, bool direct, string phrase = null)
  {
    action = habit;
    began = now;
    until = now + Length(habit, direct);
    manual = direct;
    line = phrase ?? "";
    lineId++;
    muted = false;
    if (direct)
      lastPlay = now;
    nextIdle = until + IdleGap();
    if (line.Length > 0)
      nextLine = now + 195000;
  }

  internal void Decide(long now, int hour, bool edge, bool wantCompany)
  {
    bool early = hour >= 6 && hour < 11, late = hour >= 23 || hour < 6;
    string today = DateTime.Now.ToString("yyyy-MM-dd");
    if (UntilDay(DateTime.Today) == 0 && save.Get("special") != today && (save.Get("anniversary") != "" || save.Get("since") != today))
    {
      save.Set("special", today);
      Play(Habit.Wave, now, false, "今天是我们的纪念日！");
      magic.Gain(20);
      return;
    }

    if (early && save.Get("greet") != today)
    {
      save.Set("greet", today);
      Play(Habit.Greet, now, false, "早呀，今天也一起加油！");
      return;
    }

    if (feeling == Feeling.Sulking || feeling == Feeling.Hurt)
    {
      Play(Habit.Pout, now, false);
      return;
    }

    if (edge && rng.Next(4) != 0)
    {
      Play(Habit.Perch, now, false);
      return;
    }

    if (late && rng.Next(3) != 0)
    {
      Play(Rank >= 3 && rng.Next(2) == 0 ? Habit.Doze : Habit.Yawn, now, false);
      return;
    }

    if (wantCompany && now - lastPlay >= 220000 && now >= nextLine)
    {
      if (rng.Next(3) == 0)
      {
        Play(Habit.Ask, now, false, Invite);
        return;
      }

      Play(Habit.Peek, now, false);
      return;
    }

    Habit[] happy =
    {
      Habit.Groom,
      Habit.Comb,
      Habit.Flap,
      Habit.Look,
      Habit.Peek,
      Habit.Stretch,
      Habit.Wave
    };
    Habit act = happy[rng.Next(Rank >= 1 ? happy.Length : happy.Length - 1)];
    if (feeling == Feeling.Shy)
      act = Habit.Peek;
    if (feeling == Feeling.Proud)
      act = Habit.Flap;
    Play(act, now, false);
  }

  static int Parts(float u, params int[] frames)
  {
    return frames[Math.Min(frames.Length - 1, Math.Max(0, (int)(u * frames.Length)))];
  }

  internal int Pose(long now, int normal, int look)
  {
    if (action == Habit.None || now >= until)
      return normal;
    float u = Dragon.Cap((now - began) / (float)(until - began));
    switch (action)
    {
      case Habit.Groom:
        return Parts(u, 128, 129, 130, 130, 129, 128);
      case Habit.Comb:
        return Parts(u, 132, 133, 134, 134, 135, 135, 134, 133, 132);
      case Habit.Yawn:
        return Parts(u, 136, 137, 138, 138, 139, 139, 136);
      case Habit.Pout:
        return Parts(u, 140, 141, 142, 142, 143, 143, 142);
      case Habit.Peek:
        return Parts(u, 144, 144, 145, 145, 144, 145, 147);
      case Habit.Catch:
        return Parts(u, 145, 146, 146, 147, 147, 55);
      case Habit.Ash:
        return Parts(u, 148, 148, 149, 150, 149, 150, 151, 151);
      case Habit.Flap:
        return Parts(u, 156, 157, 158, 159, 156, 157, 158, 159);
      case Habit.Perch:
        return IdleMotion.Swing(now - began, Tempo);
      case Habit.Dizzy:
        return u < .09f ? 140 : u > .88f ? 66 : 170 + (int)((now - began) / 89 % 8);
      case Habit.Greet:
      case Habit.Wave:
        return Parts(u, 88, 89, 90, 91, 90, 89, 90, 91);
      case Habit.Doze:
        return u < .16f ? 134 : u < .76f ? 135 : 48 + (int)(u * 4) % 4;
      case Habit.Look:
        return u > .46f && u < .53f ? 66 : look >= 0 ? look : 1;
      case Habit.Stretch:
        return Parts(u, 44, 45, 46, 46, 47);
      case Habit.Ask:
        return Parts(u, 144, 145, 145, 53, 52, 53, 55, 55);
      default:
        return normal;
    }
  }
}

sealed partial class Gaze
{
  readonly Character life;
  bool personal;
  int spoken;
  bool AtEdge(Rectangle r)
  {
    var a = Screen.FromRectangle(r).WorkingArea;
    int near = Math.Max(10, r.Width / 9);
    return r.Bottom >= a.Bottom - near || r.Left <= a.Left + near || r.Right >= a.Right - near;
  }

  bool CanBePlayful(long now)
  {
    return !InsideDialog && card.pace != 0 && card.snooze <= now && card.focusEnd <= now && !card.Active && card.Reaction(now) == Mode.None && !IsDown && !dragging && !Jumping(now) && !menu.Visible && !paused && !dragon.Active && now >= settleUntil && now >= previewEnd;
  }

  void RunDaily(Companion.Target t, long now, Point mouse, bool down)
  {
    if (!paused && !t.editing && now >= restoreUntil)
      life.Clock(now);
    if (paused || t.editing || now < restoreUntil || down || flight.active || !CanBePlayful(now))
    {
      playMouse.Break(now);
      return;
    }

    bool idle = t.status != Mode.Think && !Urgent(t) && (!Activity.enabled || Activity.current == Mode.None) && playing == Mode.None;
    MouseHabits(t.bounds, mouse, now, idle);
    if (!idle || life.action != Habit.None || !profile.Yes("habits"))
      return;
    if (!t.bounds.Contains(mouse) && OfferCheckIn(now))
      return;
    if (now > lastFriendlyFlight && now - lastFriendlyFlight < 5100 && !flight.active && life.lastPlay < lastFriendlyFlight)
    {
      life.lastPlay = now;
      life.Play(Habit.Ask, now, false, life.Call + "，我来陪你啦。");
      return;
    }

    if (now >= life.nextIdle && !t.bounds.Contains(mouse))
    {
      life.nextIdle = now + (life.Tempo == 0 ? 29000 : 47000);
      if (Quiet.Available())
        life.Decide(now, DateTime.Now.Hour, profile.Yes("perch") && AtEdge(t.bounds), card.pace != 0);
    }
  }

  internal void Act(Habit h, string line = null)
  {
    var t = Companion.target;
    if (paused || t == null || t.editing || Urgent(t))
    {
      if (t != null && !paused)
        card.WaitForUser();
      return;
    }

    flight.active = false;
    CancelSpells();
    card.Reset();
    previewEnd = 0;
    long now = Companion.time.ElapsedMilliseconds;
    life.Play(h, now, true, line);
    lastAttention = now;
  }

  bool UseDaily(Mode task, long now, bool urgent)
  {
    if (life.action == Habit.None)
      return false;
    if (urgent || now >= life.until || !life.manual && task != Mode.None && task != Mode.Sleep)
    {
      life.Clear();
      return false;
    }

    return !menu.Visible && !card.Visible && !dragon.Active && !dragging && !IsDown && !Jumping(now) && now >= settleUntil;
  }

  void ScheduleCharacter()
  {
    card.Interacted += delegate (string name)
    {
      life.Notice(name, Companion.time.ElapsedMilliseconds);
    };
    var actions = new ToolStripMenuItem("小白的日常");
    foreach (var h in new[]
    {
      Habit.Groom,
      Habit.Comb,
      Habit.Yawn,
      Habit.Pout,
      Habit.Peek,
      Habit.Catch,
      Habit.Flap,
      Habit.Perch,
      Habit.Doze,
      Habit.Wave
    }

    )
    {
      var habit = h;
      actions.DropDownItems.Add(Character.acts[(int)habit], null, delegate
      {
        Act(habit);
      });
    }

    menu.Items.Add(actions);
    menu.Opening += delegate
    {
      actions.Text = "小白的日常   ·   " + life.Mood;
      actions.Enabled = !paused && Companion.target != null;
    };
  }

  bool SpokenGesture(Rectangle r, int dpi, long now, Point mouse, bool anim)
  {
    bool line = anim && !life.muted && life.line.Length > 0;
    if (personal != line || line && spoken != life.lineId)
      speech.HideLine();
    personal = line;
    spoken = life.lineId;
    if (line && talk && card.focusEnd <= now)
    {
      speech.Tell(r, dpi, Mode.None, life.line, now, mouse);
      return true;
    }

    return false;
  }
}

sealed partial class PlayCard
{
  internal event Action<string> Interacted;
  internal static readonly string[] Basics =
  {
    "摸摸头",
    "喂草莓蛋糕",
    "抽星愿签",
    "石头剪刀布",
    "星光记忆",
    "专注陪伴"
  };
}
