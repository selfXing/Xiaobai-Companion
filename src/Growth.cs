using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Collections.Generic;

internal sealed partial class Character
{
  internal static readonly string[] unlock =
  {
    "保留初次相遇的问候",
    "朝你挥手，主动蹭蹭",
    "主动飞近，专属称呼",
    "抱着尾巴入睡",
    "契约星阵和金色流光",
    "完整龙族变身和专属问候"
  };
  internal string Favorite
  {
    get
    {
      int max = 0;
      string fav = "还在探索";
      foreach (string name in Keys())
      {
        int times = save.Num("used." + name);
        if (times > max)
        {
          max = times;
          fav = name;
        }
      }

      return fav;
    }
  }

  IEnumerable<string> Keys()
  {
    foreach (var s in PlayCard.Basics)
      yield return s;
    foreach (var s in Dragon.Titles)
      if (s.Length > 0)
        yield return s;
    yield return "轻抚头发";
  }

  internal DateTime Anniversary
  {
    get
    {
      DateTime dt;
      return DateTime.TryParseExact(save.Get("anniversary", save.Get("since")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt : DateTime.Today;
    }
  }

  internal int UntilDay(DateTime today)
  {
    DateTime a = Anniversary;
    DateTime next = new DateTime(today.Year, a.Month, Math.Min(a.Day, DateTime.DaysInMonth(today.Year, a.Month)));
    if (next < today.Date)
      next = new DateTime(today.Year + 1, a.Month, Math.Min(a.Day, DateTime.DaysInMonth(today.Year + 1, a.Month)));
    return (next - today.Date).Days;
  }

  internal string Hello
  {
    get
    {
      return Welcome;
    }
  }
}

sealed partial class PlayCard
{
  internal Character life;
  internal Action<int> selectOutfit, selectPin, selectHue;
  internal Action<Habit, string> doAct;
  internal Action openChat, openPersonal;
  internal static readonly string[] dresses =
  {
    "月白原裙",
    "樱花春宴",
    "冰晶礼服",
    "星夜斗篷"
  };
  internal static readonly string[] pins =
  {
    "原版交织结",
    "双樱花",
    "小王冠",
    "冰晶发簪"
  };
  internal static readonly string[] hues =
  {
    "紫罗兰",
    "玫瑰粉",
    "星海蓝"
  };
  internal void DailyPage()
  {
    var choices = new[]
    {
      Habit.Groom,
      Habit.Comb,
      Habit.Yawn,
      Habit.Peek,
      Habit.Catch,
      Habit.Pout,
      Habit.Perch,
      Habit.Dizzy,
      Habit.Flap,
      Habit.Doze
    };
    var names = new List<string>();
    foreach (Habit h in choices)
      names.Add(Character.acts[(int)h]);
    names.Add("更多魔法");
    names.Add("返回互动");
    Present("现在的心情   ·   " + life.Mood, "好感 " + life.magic.affection + "   ·   " + life.RankName + "   ·   " + (life.Call == "你" ? "来玩吧" : life.Call), names.ToArray(), 2, delegate (int k)
    {
      if (k == 10)
        AdditionalSpells();
      else if (k == 11)
        Home();
      else
        doAct(choices[k], null);
    }, 40000, false, "小白   ·   日常动作");
  }

  internal void Growth()
  {
    int i = life.Rank;
    string caption = i == 5 ? "我们已经是永恒伙伴了。" : "再攒 " + (Character.ranksAt[i + 1] - life.magic.affection) + " 好感，成为「" + Character.ranks[i + 1] + "」。";
    Present(life.RankName + "   ·   好感 " + life.magic.affection, caption, new[] { "换装衣橱", "头饰搭配", "魔法颜色", "称呼与纪念日", "陪伴记录", "成长路线", "变身预览", "龙族变身", "魔力与好感", "返回互动" }, 2, delegate (int k)
    {
      if (k == 0)
        Closet(0);
      else if (k == 1)
        Closet(1);
      else if (k == 2)
        Closet(2);
      else if (k == 3)
        openPersonal();
      else if (k == 4)
        Journal();
      else if (k == 5)
        Road();
      else if (k == 6)
        cast(Spell.Trial);
      else if (k == 7)
        cast(Spell.Ascend);
      else if (k == 8)
        MagicDetail();
      else
        Home();
    }, 45000, false, "小白   ·   成长手册");
  }

  void Road()
  {
    var buttons = (string[])Character.ranks.Clone();
    for (int j = 0; j < 6; j++)
      buttons[j] += "  " + Character.ranksAt[j];
    var rows = new List<string>(buttons);
    rows.Add("摸摸头");
    rows.Add("返回成长");
    Present("好感与解锁", "点选每个等级，看看对应的能力。", rows.ToArray(), 2, delegate (int k)
    {
      if (k == 7)
      {
        Growth();
        return;
      }

      if (k == 6)
      {
        Launch(0);
        return;
      }

      headline = Character.ranks[k] + "   ·   " + (k <= life.Rank ? "已达成" : "好感 " + Character.ranksAt[k]);
      copy = Character.unlock[k];
      Invalidate();
    }, 60000, false, "小白   ·   成长路线");
    for (int i = 0; i <= life.Rank; i++)
      buttonsAt(i).tone = 1;
  }

  Choice buttonsAt(int i)
  {
    return buttons[i];
  }

  internal void Closet(int tab)
  {
    var titles = tab == 0 ? dresses : tab == 1 ? pins : hues;
    int selected = life.save.Num(tab == 0 ? "outfit" : tab == 1 ? "pin" : "hue", 0, 0, titles.Length - 1);
    var names = new List<string>(titles);
    if (tab == 2)
      names.Add("试试龙息");
    names.Add(tab == 0 ? "头饰搭配" : "换装衣橱");
    names.Add("返回成长");
    Present(titles[selected], tab == 0 ? "待机时穿完整套装，做动作时保留配色。" : tab == 1 ? "原来的交织结会一直保留。" : "改变火球、龙焰绘画和龙息的颜色。", names.ToArray(), 2, delegate (int i)
    {
      if (i < titles.Length)
      {
        if (tab == 0)
          selectOutfit(i);
        else if (tab == 1)
          selectPin(i);
        else
          selectHue(i);
        Closet(tab);
        return;
      }

      if (i == 4)
        Closet(tab == 0 ? 1 : 0);
      else if (i == 5)
        Growth();
      else
        cast(Spell.Breath);
    }, 60000, false, "小白   ·   " + (tab == 0 ? "换装衣橱" : tab == 1 ? "头饰搭配" : "魔法颜色"));
    for (int i = 0; i < titles.Length; i++)
      buttons[i].tone = selected == i ? 1 : 0;
    Invalidate();
  }

  internal void Journal()
  {
    int days = life.save.Num("days"), away = life.UntilDay(DateTime.Today);
    Present("陪伴了 " + Character.Duration(life.total), "相遇于 " + life.save.Get("since") + "   ·   共 " + days + " 天见面", new[] { "常用互动", "合拍纪录", "纪念日", "返回成长" }, 2, delegate (int k)
    {
      if (k == 3)
      {
        Growth();
        return;
      }

      if (k == 0)
      {
        headline = "最常玩 · " + life.Favorite;
        copy = "收藏「" + levels[Rank] + "」 " + stars + " 星   ·   猜拳胜 " + wins + " 次";
      }
      else if (k == 1)
      {
        headline = "最高连击 " + life.save.Num("best") + " 拍";
        copy = "合拍星 " + dragon.book.Stars + "/5   ·   记忆挑战最高 " + best + " 步";
      }
      else
      {
        headline = life.Anniversary.ToString("MM 月 dd 日");
        copy = away == 0 ? "今天是我们的纪念日！" : "距离下个纪念日还有 " + away + " 天。";
      }

      Invalidate();
    }, 60000, false, "小白   ·   陪伴记录");
  }
}

sealed partial class Gaze
{
  Form personalWindow;
  long outfitView;
  void SetLook(string type, int choice)
  {
    profile.Set(type, choice);
    profile.Flush(true);
    skin.outfit = profile.Num("outfit", 0, 0, 3);
    skin.ornament = profile.Num("pin", 0, 0, 3);
    dragon.fireColor = profile.Num("hue", 0, 0, 2);
    if (type != "hue")
    {
      outfitView = Companion.time.ElapsedMilliseconds + 9500;
      dragon.ReleaseTwins();
      ReleaseFrames();
      rendered = -1;
    }
  }

  void SetupGrowth()
  {
    skin.outfit = profile.Num("outfit", 0, 0, 3);
    skin.ornament = profile.Num("pin", 0, 0, 3);
    dragon.fireColor = profile.Num("hue", 0, 0, 2);
    card.life = life;
    card.selectOutfit = i => SetLook("outfit", i);
    card.selectPin = i => SetLook("pin", i);
    card.selectHue = i => SetLook("hue", i);
    card.doAct = Act;
    card.openPersonal = Personalize;
    card.openChat = ShowChat;
    var nav = new ToolStripMenuItem("成长与衣橱");
    nav.DropDownItems.Add("成长手册", null, delegate
    {
      OpenBook(0);
    });
    nav.DropDownItems.Add("衣橱与头饰", null, delegate
    {
      OpenBook(1);
    });
    nav.DropDownItems.Add("陪伴记录", null, delegate
    {
      OpenBook(2);
    });
    nav.DropDownItems.Add("称呼与纪念日", null, delegate
    {
      Personalize();
    });
    nav.DropDownItems.Add("聊天", null, delegate
    {
      ShowChat();
    });
    menu.Items.Insert(1, nav);
    menu.Opening += delegate
    {
      nav.Enabled = !paused && Companion.target != null;
    };
  }

  void OpenBook(int page)
  {
    var t = Companion.target;
    if (t == null || paused)
      return;
    CancelSpells();
    life.Clear();
    card.Attach(t);
    if (page == 0)
      card.Growth();
    else if (page == 1)
      card.Closet(0);
    else
      card.Journal();
  }

  internal static string SafeName(string text)
  {
    var b = new StringBuilder();
    var e = StringInfo.GetTextElementEnumerator(text.Trim());
    int i = 0;
    while (e.MoveNext() && i < 10)
    {
      var s = e.GetTextElement();
      if (Char.IsControl(s, 0) || s.Length > 8)
        continue;
      b.Append(s);
      i++;
    }

    return b.ToString();
  }

  internal static Rectangle Beside(Rectangle pet, int width, int height)
  {
    var a = Screen.FromRectangle(pet).WorkingArea;
    int x = pet.Left - width - 8;
    if (x < a.Left)
      x = pet.Right + 8;
    return Bound(new Rectangle(x, pet.Top + (pet.Height - height) / 2, Math.Min(width, a.Width), Math.Min(height, a.Height)), a);
  }

  void Personalize()
  {
    card.Reset();
    if (personalWindow != null && !personalWindow.IsDisposed)
    {
      personalWindow.Activate();
      return;
    }

    var t = Companion.target;
    if (t == null)
      return;
    var window = personalWindow = new Form
    {
      Text = "小白 · 称呼与纪念日",
      TopMost = true,
      StartPosition = FormStartPosition.Manual,
      FormBorderStyle = FormBorderStyle.FixedDialog,
      MaximizeBox = false,
      MinimizeBox = false,
      AutoScaleMode = AutoScaleMode.None,
      BackColor = Color.FromArgb(250, 248, 255),
      Font = new Font("Microsoft YaHei UI", 10)
    };
    float z = Math.Min(2.5f, t.dpi / 96f);
    window.ClientSize = new Size((int)(303 * z), (int)(260 * z));
    var name = new TextBox
    {
      Text = profile.Get("call"),
      MaxLength = 20
    };
    var date = new DateTimePicker
    {
      Format = DateTimePickerFormat.Custom,
      CustomFormat = "yyyy 年 MM 月 dd 日",
      Value = life.Anniversary
    };
    var save = new System.Windows.Forms.Button
    {
      Text = "保存",
      BackColor = Color.FromArgb(116, 78, 195),
      ForeColor = Color.White,
      FlatStyle = FlatStyle.Flat
    };
    var dismiss = new System.Windows.Forms.Button
    {
      Text = "取消",
      DialogResult = DialogResult.Cancel
    };
    var first = new Label
    {
      Text = "小白怎么称呼你？",
      AutoSize = false
    };
    var second = new Label
    {
      Text = "我们的纪念日",
      AutoSize = false
    };
    Action<Control, int, int, int, int> add = (ctrl, x, y, w, h) =>
    {
      ctrl.SetBounds((int)(x * z), (int)(y * z), (int)(w * z), (int)(h * z));
      window.Controls.Add(ctrl);
    };
    add(first, 20, 22, 260, 26);
    add(name, 20, 52, 263, 31);
    add(second, 20, 105, 260, 27);
    add(date, 20, 133, 263, 32);
    add(dismiss, 20, 201, 122, 36);
    add(save, 159, 201, 124, 36);
    window.AcceptButton = save;
    window.CancelButton = dismiss;
    save.Click += delegate
    {
      string s = SafeName(name.Text);
      profile.Set("call", s == "" ? "你" : s);
      profile.Set("anniversary", date.Value.ToString("yyyy-MM-dd"));
      profile.Flush(true);
      window.Close();
    };
    window.ActiveControl = name;
    window.Bounds = Beside(t.bounds, window.Width, window.Height);
    window.Show();
    window.Activate();
  }
}
