using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class PlayCard
{
  Dragon dragon;
  Action<Spell> cast;
  int magicPage;
  bool chargingFire;
  int lastFill = -1, shownPower = -1;
  static readonly string[] spellHints =
  {
    "轻点吐火球，按住蓄力，松开喷火。",
    "忍不住啦……喷出一串紫色烟圈！",
    "结界持续 8 秒，点我会泛起涟漪。",
    "移动鼠标引星，点我提前收回。",
    "移动鼠标选落点，点我可以取消。",
    "消耗 100 魔力，展开双翼约 10 秒。",
    "碰一碰我的小龙尾，看我往哪躲。",
    "看一遍打字动作。演练不会攒星。",
    "看看好感、魔力和打字合拍设置。",
    "回到互动菜单。",
    "还有分身、星空和龙族变身。",
    "看看长裙形态，不消耗魔力。"
  };
  internal void Hook(Dragon d, Action<Spell> handler)
  {
    dragon = d;
    cast = handler;
    MouseDown += delegate (object s, MouseEventArgs e)
    {
      if (magicPage == 1 && e.Button == MouseButtons.Left && Hit(e.Location) == 0)
      {
        dragon.charging = Now;
        chargingFire = true;
        expire = Now + 30000;
        lastFill = -1;
        Invalidate();
      }
    };
    MouseUp += delegate (object s, MouseEventArgs e)
    {
      if (chargingFire && e.Button == MouseButtons.Left)
        Uncharge();
    };
  }

  void Uncharge()
  {
    if (!chargingFire)
      return;
    chargingFire = false;
    dragon.charging = -1;
    Invalidate();
  }

  void LeaveMagic()
  {
    Uncharge();
    magicPage = 0;
    shownPower = -1;
  }

  void MagicTick(long now)
  {
    if (magicPage == 0)
      return;
    if (chargingFire && !Capture && now > dragon.charging + 200)
      Uncharge();
    int fill = chargingFire ? (int)Math.Min(240, Math.Max(0, now - dragon.charging) / 10) : -1;
    if (lastFill != fill || shownPower != dragon.book.mana)
    {
      lastFill = fill;
      shownPower = dragon.book.mana;
      Invalidate();
    }
  }

  void PaintMagic(Graphics g)
  {
    var b = dragon.book;
    float amount = chargingFire ? Math.Min(1, (Now - dragon.charging) / 2300f) : b.mana / 100f;
    Tile(g, new RectangleF(17, 62, 164, 6), 3, "EEE7F9");
    if (amount > 0)
      Tile(g, new RectangleF(17, 62, Math.Max(6, 164 * amount), 6), 3, chargingFire ? (Now - dragon.charging >= 2300 ? "E66294" : Now - dragon.charging >= 450 ? "A940F4" : "8770F4") : b.mana == 100 ? "8657DB" : "AC89E8");
    if (chargingFire)
      Tile(g, new RectangleF(48, 60, 2, 10), 1, "5D3A96");
    for (int i = 0; i < 5; i++)
    {
      float x = 198 + 16 * i;
      using (var path = new GraphicsPath())
      {
        PointF[] ps = new PointF[10];
        for (int k = 0; k < 10; k++)
        {
          double a = k * Math.PI * .2;
          float radius = (k % 2 == 0 ? 6.8f : 3.4f);
          ps[k] = new PointF(x + (float)Math.Sin(a) * radius, 65 - (float)Math.Cos(a) * radius);
        }

        path.AddPolygon(ps);
        using (var brush = new SolidBrush(C(i < b.Stars ? (b.Heart ? "FA8EAD" : "FFBF55") : b.energy == 2 * i + 1 ? "FFDF9D" : "DED4EE")))
          g.FillPath(brush, path);
      }
    }

    Label(g, b.Meter, new Rectangle(61, 28, 199, 27), 16, "33254D", true);
  }

  string Hint()
  {
    if (chargingFire)
    {
      long held = Now - dragon.charging;
      if (held >= 2300)
        return "阿……嚏！松开就会打喷嚏啦！";
      if (held >= 1560)
        return "龙息已蓄满，再按就要打喷嚏啦！";
      if (held >= 450)
        return "松开喷紫焰，继续按会喷得更远。";
      return "已点燃，继续按住可以蓄力。";
    }

    var b = dragon.book;
    if (magicPage == 1 && hot >= 0 && hot < spellHints.Length)
    {
      if (hot == 5 && b.mana < 100)
        return "再攒 " + (100 - b.mana) + " 点魔力就能觉醒啦。";
      return spellHints[hot];
    }

    if (magicPage == 3 && hot >= 0 && hot < moreHints.Length)
      return moreHints[hot];
    if (magicPage == 2)
    {
      switch (hot)
      {
        case 0:
          return "只根据输入时间估算，不读取按键。";
        case 1:
          return "减少粒子、光晕和动画帧数。";
        case 2:
          return "看我跟着节奏敲键盘。";
        case 3:
          return "轻抚头发或摸摸头，好感 +1。";
        case 4:
          return "看看积攒魔力和合拍星的方法。";
        case 5:
          return "去试试龙息、追光和觉醒。";
      }
    }

    return b.Heart && magicPage != 3 ? "合拍星已满！下次喷火会绽放心形。" : copy;
  }

  internal void MagicHome()
  {
    if (dragon == null)
      return;
    Schedule(Now);
    Present("", "轻点吐火球，按住蓄力，松开喷火。", new[] { "紫焰龙息", "龙焰喷嚏", "龙鳞守护", "星轨追光", "魔法传送", "龙族觉醒", "逗逗尾巴", "合拍演练", "魔力与好感", "返回互动", "更多魔法", "变身预览" }, 2, SelectSpell, 45000, true, "小白   ·   龙族魔法");
    magicPage = 1;
    buttons[10].tone = 1;
    buttons[0].tone = 1;
    buttons[1].tone = 0;
    buttons[5].tone = dragon.book.mana >= 100 ? 1 : 0;
    Invalidate();
  }

  void SelectSpell(int index)
  {
    if (index == 10)
    {
      AdditionalSpells();
      return;
    }

    if (index == 11)
    {
      cast(Spell.Trial);
      return;
    }

    if (index == 8)
    {
      MagicDetail();
      return;
    }

    if (index == 9)
    {
      Home();
      return;
    }

    Spell[] options =
    {
      Spell.Spark,
      Spell.Sneeze,
      Spell.Guard,
      Spell.Comets,
      Spell.Warp,
      Spell.Awaken,
      Spell.Tail,
      Spell.Demo
    };
    long held = chargingFire ? Now - dragon.charging : 0;
    Spell which = index == 0 && chargingFire ? Dragon.FireFor(held) : options[index];
    Uncharge();
    cast(which);
    if (which == Spell.Breath)
      dragon.ScaleFire(held);
  }

  internal void MagicDetail()
  {
    if (dragon == null)
      return;
    var b = dragon.book;
    Present("", "合拍星 " + b.Stars + "/5   ·   打字攒星，满星送爱心焰", new[] { "打字合拍  " + (b.rhythm ? "开" : "关"), "轻量特效  " + (b.gentle ? "开" : "关"), "合拍演练", "摸摸头", "怎么攒魔力", "返回魔法" }, 2, delegate (int i)
    {
      if (i <= 1)
      {
        if (i == 0)
        {
          b.rhythm = !b.rhythm;
          dragon.rhythm.Reset();
          dragon.lastBeat = -8000;
        }

        if (i == 1)
          b.gentle = !b.gentle;
        b.SaveOptions();
        MagicDetail();
      }
      else if (i == 2)
        cast(Spell.Demo);
      else if (i == 3)
        Launch(0);
      else if (i == 4)
        Guide();
      else
        MagicHome();
    }, 45000, true, "小白   ·   " + b.Bond + "   ·   魔力与好感");
    magicPage = 2;
    buttons[0].tone = b.rhythm ? 1 : 0;
    buttons[1].tone = b.gentle ? 1 : 0;
    Invalidate();
  }

  void Guide()
  {
    Present("怎么积攒魔力？", "每颗互动星 +2，摸头好感 +1、魔力 +2。", new[] { "打字和工作", "返回魔法" }, 2, delegate (int i)
    {
      if (i == 1)
      {
        MagicHome();
        return;
      }

      Present("跟着你的节奏", "打字合拍 +2，工作每分钟 +2，完成 +12。", new[] { "合拍星说明", "返回魔法" }, 2, delegate (int n)
      {
        if (n == 1)
        {
          MagicHome();
          return;
        }

        Present("合拍星和爱心焰", "每两拍攒一颗，五颗送一次爱心紫焰。", new[] { "魔力与好感", "返回魔法" }, 2, delegate (int k)
        {
          if (k == 0)
            MagicDetail();
          else
            MagicHome();
        });
      });
    });
  }

  static readonly string[] moreHints =
  {
    "移动鼠标，画一道会消散的火焰。",
    "小白为你降下一阵流星雨。",
    "两只小分身会追着对方飞。",
    "吐出带有冰晶和雪花的龙息。",
    "看我不小心把自己熏黑……",
    "好感 50 解锁，免费释放。",
    "先看看长裙形态，预览不耗魔力。",
    "好感 80 解锁，消耗 100 点魔力。",
    "回到基础龙族魔法。",
    "回到互动菜单。"
  };
  internal void AdditionalSpells()
  {
    Present("", "在按钮上停一下，看看怎么玩。", new[] { "龙焰绘画", "星空降临", "分身魔法", "冰晶龙息", "失控演练", "契约星阵", "变身预览", "龙族变身", "基础魔法", "返回互动" }, 2, delegate (int i)
    {
      if (i == 8)
        MagicHome();
      else if (i == 9)
        Home();
      else
        cast(new[] { Spell.Ink, Spell.Shower, Spell.Twins, Spell.Frost, Spell.Fizzle, Spell.Nova, Spell.Trial, Spell.Ascend }[i]);
    }, 45000, true, "小白   ·   更多魔法");
    magicPage = 3;
    buttons[0].tone = buttons[6].tone = 1;
    buttons[1].tone = 0;
    Invalidate();
  }

  internal void BondLocked(int need)
  {
    Present("好感达到 " + need + " 解锁", "目前好感 " + dragon.book.affection + "。可以先看长裙形态。", new[] { "变身预览", "更多魔法" }, 2, delegate (int k)
    {
      if (k == 0)
        cast(Spell.Trial);
      else
        AdditionalSpells();
    });
  }

  internal void NotReady()
  {
    Present("还差 " + (100 - dragon.book.mana) + " 点魔力", "一起工作、打字或玩游戏都能积攒。", new[] { "怎么攒魔力", "返回魔法" }, 2, delegate (int i)
    {
      if (i == 0)
        Guide();
      else
        MagicHome();
    });
  }

  internal void WaitForUser()
  {
    Present("先看看工作提醒吧", "处理完需要确认的事情，再来找我玩。", new[] { "知道啦" }, 1, delegate (int i)
    {
      CloseCard();
    }, 4200);
  }

  internal void Stretch()
  {
    Present("一起伸个懒腰吧", "陪你忙了半小时，抬头看看远处吧。", new string[0], 1, null, 5800, false, "小白   ·   休息片刻");
  }
}

sealed partial class Gaze
{
  readonly Dragon dragon;
  readonly MagicLayers layers = new MagicLayers();
  readonly string dataHome;
  byte renderedAlpha = 255;
  Companion.Target warpSource;
  [DllImport("user32.dll")]
  static extern IntPtr WindowFromPoint(Point p);
  bool Urgent(Companion.Target t)
  {
    var j = Activity.enabled ? Activity.current : Mode.None;
    return t.status == Mode.Ask || t.status == Mode.Fail || j == Mode.Ask || j == Mode.Fail;
  }

  void SetupSpells()
  {
    card.Hook(dragon, StartSpell);
    var magic = new ToolStripMenuItem("龙族魔法");
    menu.Items.Add(magic);
    magic.DropDownItems.Add("打开魔法面板", null, delegate
    {
      OpenMagic(false);
    });
    magic.DropDownItems.Add("更多魔法与变身", null, delegate
    {
      OpenMagic(false);
      card.AdditionalSpells();
    });
    var sequence = new[]
    {
      Spell.Spark,
      Spell.Breath,
      Spell.Sneeze,
      Spell.Guard,
      Spell.Comets,
      Spell.Warp,
      Spell.Awaken,
      Spell.Tail,
      Spell.Demo
    };
    foreach (Spell item in sequence)
    {
      Spell local = item;
      magic.DropDownItems.Add(item == Spell.Demo ? "合拍演练" : Dragon.Titles[(int)item], null, delegate
      {
        StartSpell(local);
      });
    }

    magic.DropDownItems.Add(new ToolStripSeparator());
    magic.DropDownItems.Add("魔力与好感", null, delegate
    {
      OpenMagic(true);
    });
    var keys = new ToolStripMenuItem("打字合拍")
    {
      CheckOnClick = true
    };
    var soft = new ToolStripMenuItem("轻量特效")
    {
      CheckOnClick = true
    };
    keys.Click += delegate
    {
      dragon.book.rhythm = keys.Checked;
      dragon.rhythm.Reset();
      dragon.lastBeat = -8000;
      dragon.book.SaveOptions();
    };
    soft.Click += delegate
    {
      dragon.book.gentle = soft.Checked;
      dragon.book.SaveOptions();
    };
    magic.DropDownItems.Add(keys);
    magic.DropDownItems.Add(soft);
    menu.Opening += delegate
    {
      magic.Enabled = !paused && Companion.target != null;
      magic.Text = "龙族魔法   ·   " + dragon.book.mana + "/100";
      keys.Checked = dragon.book.rhythm;
      soft.Checked = dragon.book.gentle;
    };
  }

  void OpenMagic(bool detail)
  {
    var t = Companion.target;
    if (t == null || paused)
      return;
    CancelSpells();
    card.Attach(t);
    if (detail)
      card.MagicDetail();
    else
      card.MagicHome();
  }

  void CancelSpells()
  {
    warpSource = null;
    dragon.Reset();
    layers.HideAll();
  }

  void StartSpell(Spell spell)
  {
    var t = Companion.target;
    long now = Companion.time.ElapsedMilliseconds;
    if (t == null || t.editing || paused || now < restoreUntil || (!t.solo && (now - t.seen > 1900 || !Companion.Visible(t.window))))
      return;
    card.Attach(t);
    if (Urgent(t))
    {
      card.WaitForUser();
      return;
    }

    if (spell == Spell.Ascend && dragon.book.affection < 80)
    {
      card.BondLocked(80);
      return;
    }

    if (spell == Spell.Nova && dragon.book.affection < 50)
    {
      card.BondLocked(50);
      return;
    }

    if ((spell == Spell.Awaken || spell == Spell.Ascend) && dragon.book.mana < 100)
    {
      card.NotReady();
      return;
    }

    flight.active = false;
    life.Clear();
    if (spell != Spell.Cuddle && spell != Spell.Demo && spell != Spell.Stretch)
      life.Notice(Dragon.Titles[(int)spell], now);
    if (spell == Spell.Tail && life.tailCount >= 3)
    {
      Act(Habit.Pout, "尾巴要藏起来啦！");
      return;
    }

    card.Reset();
    previewEnd = 0;
    jumpAt = -JumpDuration;
    lastAttention = now;
    warpSource = spell == Spell.Warp ? t : null;
    dragon.Cast(spell, now, t.bounds, Screen.FromRectangle(t.bounds).WorkingArea, Cursor.Position);
    if (spell == Spell.Twins)
      dragon.Twins(skin);
    if (profile.Yes("accident") && life.rng.Next(20) == 0)
      dragon.Accident();
    speech.HideLine();
    timer.Interval = 16;
  }

  Point ambientPointer;
  bool havePointer;
  void Ambient(Companion.Target t, long now, Point p, bool down)
  {
    var r = t.bounds;
    bool moved = havePointer && p != ambientPointer;
    ambientPointer = p;
    havePointer = true;
    if (paused || t.editing || now < restoreUntil)
    {
      dragon.rhythm.Reset();
      return;
    }

    Mode job = Activity.enabled ? Activity.current : Mode.None;
    bool busy = (job >= Mode.Think && job <= Mode.Fix) || (t.status == Mode.Think && job == Mode.None);
    dragon.Work(now, busy, Activity.enabled);
    bool free = !trip.Active && !bed.Held && !flight.active && !IsDown && !down && !Jumping(now) && !dragging && now >= settleUntil && previewEnd <= now && !card.Active && card.Reaction(now) == Mode.None && !menu.Visible && !dragon.Casting && !Urgent(t);
    if (!free)
    {
      dragon.rhythm.Reset();
      dragon.BreakTouch();
      return;
    }

    if (dragon.book.rhythm && dragon.rhythm.Sample(p, down, now))
    {
      dragon.Beat(now, true);
      lastAttention = now;
    }

    if (busy || job == Mode.Happy || playing != Mode.None || dragon.RhythmScene)
    {
      dragon.BreakTouch();
      return;
    }

    if (r.Contains(p) && Visible && WindowFromPoint(p) == Handle)
    {
      if (moved)
      {
        var local = new Point((p.X - r.Left) * 192 / r.Width, (p.Y - r.Top) * 208 / r.Height);
        Spell found = dragon.Touch(local, now);
        if (found != Spell.None)
        {
          if (found == Spell.Cuddle)
          {
            dragon.Affection(now);
            life.Notice("轻抚头发", now);
          }

          StartSpell(found);
          return;
        }
      }
    }
    else
      dragon.BreakTouch();
    if (!InsideDialog && dragon.RestDue && card.Eligible(now, Mode.None, !nearActor(r, p)) && Quiet.Available())
    {
      dragon.Rested();
      StartSpell(Spell.Stretch);
      card.Stretch();
    }
  }

  void AdvanceSpell(Companion.Target t, Rectangle r, Point mouse, long now, Mode task, bool important)
  {
    if (important)
    {
      CancelSpells();
      return;
    }

    if (!dragon.Casting && dragon.charging < 0 && now - dragon.lastBeat >= 2650)
    {
      dragon.now = now;
      return;
    }

    if (dragon.spell == Spell.Warp && !dragon.warped && (warpSource == null || t.window != warpSource.window || t.pid != warpSource.pid || r != warpSource.bounds))
    {
      CancelSpells();
      return;
    }

    bool quiet = task != Mode.None && task != Mode.Sleep || card.focusEnd > now || card.snooze > now;
    dragon.Step(now, mouse, r, Screen.FromRectangle(r).WorkingArea, quiet);
    if (dragon.spell == Spell.Warp && !dragon.warped && now >= dragon.warpAt)
    {
      dragon.warped = true;
      if (IsDown || t.editing || !Owned(t, warpSource.window, warpSource.pid) || now - t.seen > 1900)
      {
        dragon.Stop();
        return;
      }

      if (Beyond(r.Location, dragon.destination, Slop(t.dpi)))
        CommitMove(t, new Rectangle(dragon.destination, r.Size), now);
    }
  }
}
