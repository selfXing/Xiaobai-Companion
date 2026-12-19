using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Globalization;

sealed partial class PlayCard : PassiveSurface
{
  [DllImport("user32.dll")]
  static extern uint GetDpiForWindow(IntPtr h);
  const int W = 288;
  float scale = 1;
  int height = 100;
  int hot = -1;
  readonly Bitmap portrait;
  readonly List<Choice> buttons = new List<Choice>();
  class Choice
  {
    public string text;
    public Rectangle box;
    public Action action;
    public int tone;
  }

  string headline = "", copy = "", topline = "";
  bool home;
  Action<int> choose;
  long expire;
  Rectangle anchor;
  readonly string file;
  internal int stars, pace = 2, best, wins;
  internal bool direct = true;
  internal long focusEnd, nextVisit, snooze, actionEnd;
  internal int revision;
  internal Mode motion = Mode.None;
  internal static readonly string[] rates =
  {
    "关闭",
    "偶尔",
    "适中",
    "活泼"
  };
  internal static readonly int[] minutes =
  {
    0,
    25,
    12,
    5
  };
  internal static readonly int[] chance =
  {
    0,
    25,
    35,
    60
  };
  static readonly string[] levels =
  {
    "初见",
    "熟悉",
    "默契",
    "挚友",
    "星辰搭档"
  };
  static readonly int[] limits =
  {
    0,
    10,
    30,
    60,
    100
  };
  static readonly string[] moves =
  {
    "石头",
    "剪刀",
    "布"
  };
  static readonly string[] symbols =
  {
    "月亮",
    "星星",
    "太阳"
  };
  readonly Random random = new Random();
  int lastInvite = -1, opponent, stage = -1, at, level;
  readonly List<int> sequence = new List<int>();
  long memoryStart, flashEnd;
  int flash = -1;
  internal bool invite;
  internal bool Active
  {
    get
    {
      return Visible;
    }
  }

  internal long Now
  {
    get
    {
      return Companion.time.ElapsedMilliseconds;
    }
  }

  internal PlayCard(Skin skin, string storage)
  {
    file = storage;
    AutoScaleMode = AutoScaleMode.None;
    FormBorderStyle = FormBorderStyle.None;
    StartPosition = FormStartPosition.Manual;
    DoubleBuffered = true;
    Text = "小白 · 互动";
    BackColor = Color.FromArgb(254, 253, 255);
    portrait = skin.Render(55, new Size(192, 208));
    try
    {
      if (file != null && File.Exists(file))
      {
        var values = File.ReadAllLines(file);
        if (values.Length == 6)
        {
          stars = Read(values[0], 0, 99999, 0);
          wins = Read(values[1], 0, 99999, 0);
          best = Read(values[2], 0, 7, 0);
          pace = Read(values[3], 0, 3, 2);
          direct = values[4] != "0";
          long until;
          if (long.TryParse(values[5], out until))
            snooze = Now + Math.Max(0, Math.Min(3600000, until - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }
      }
    }
    catch (Exception)
    {
    }

    Schedule(Now);
    MouseMove += delegate (object sender, MouseEventArgs e)
    {
      int n = Hit(e.Location);
      if (n != hot)
      {
        hot = n;
        Cursor = n >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
      }
    };
    MouseLeave += delegate
    {
      hot = -1;
      Invalidate();
    };
    MouseClick += delegate (object sender, MouseEventArgs e)
    {
      if (e.Button == MouseButtons.Right)
      {
        CloseCard();
        return;
      }

      int i = Hit(e.Location);
      if (chargingFire && i != 0)
      {
        Uncharge();
        return;
      }

      if (i >= 0 && e.Button == MouseButtons.Left)
      {
        var b = buttons[i];
        b.action();
      }
    };
  }

  static int Read(string s, int lo, int hi, int fallback)
  {
    int n;
    return int.TryParse(s, out n) && n >= lo && n <= hi ? n : fallback;
  }

  internal void Save()
  {
    if (file == null)
      return;
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(file));
      long until = snooze > Now ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + snooze - Now : 0;
      File.WriteAllLines(file, new[] { stars.ToString(), wins.ToString(), best.ToString(), pace.ToString(), direct ? "1" : "0", until.ToString() });
    }
    catch (Exception)
    {
    }
  }

  internal void Schedule(long now)
  {
    nextVisit = now + (pace == 0 ? 3600000 : minutes[pace] * 60000);
  }

  internal void SetPace(int n)
  {
    pace = n;
    snooze = 0;
    Schedule(Now);
    if (n == 0 && invite)
      CloseCard();
    Save();
  }

  internal void Snooze()
  {
    snooze = Now + 3600000;
    CloseCard();
    Schedule(Now);
    Save();
  }

  int Rank
  {
    get
    {
      int i = 0;
      while (i < 4 && stars >= limits[i + 1])
        i++;
      return i;
    }
  }

  internal string Status
  {
    get
    {
      return (life == null ? levels[Rank] : life.RankName + "  ·  " + life.Mood) + "  ·  " + stars + " 星";
    }
  }

  internal string FocusText
  {
    get
    {
      long ms = Math.Max(0, focusEnd - Now);
      return string.Format("{0:00}:{1:00}", ms / 60000, (ms / 1000) % 60);
    }
  }

  internal void Attach(Companion.Target t)
  {
    if (t == null)
      return;
    uint dpi = t.solo ? (uint)t.dpi : GetDpiForWindow(t.window);
    float s = Math.Min(2.5f, Math.Max(1f, dpi / 96f));
    Rectangle target = atHome && !homeAnchor.IsEmpty ? homeAnchor : t.bounds;
    if (anchor == target && scale == s)
      return;
    scale = s;
    anchor = target;
    if (Visible)
      Position();
  }

  void Position()
  {
    if (anchor.IsEmpty)
      return;
    var a = Screen.FromRectangle(anchor).WorkingArea;
    int width = (int)Math.Ceiling(W * scale), h = (int)Math.Ceiling(height * scale);
    int left = anchor.Left - width - (int)(4 * scale);
    if (left < a.Left + 4)
      left = anchor.Right + (int)(4 * scale);
    int top = anchor.Top + anchor.Height / 2 - h / 2;
    if (left + width > a.Right - 4)
    {
      top = anchor.Top - h - 8;
      if (top < a.Top)
        top = anchor.Bottom + 8;
    }

    left = Math.Max(a.Left + 4, Math.Min(a.Right - width - 4, left));
    top = Math.Max(a.Top + 4, Math.Min(a.Bottom - h - 4, top));
    Bounds = new Rectangle(left, top, width, h);
    using (var path = Rounded(new RectangleF(0, 0, width, h), 16 * scale))
    {
      var old = Region;
      Region = new Region(path);
      if (old != null)
        old.Dispose();
    }
  }

  int Hit(Point p)
  {
    return buttons.FindIndex(b => b.box.Contains((int)(p.X / scale), (int)(p.Y / scale)));
  }

  static GraphicsPath Rounded(RectangleF r, float radius)
  {
    GraphicsPath p = new GraphicsPath();
    float d = 2 * radius;
    p.AddArc(r.Left, r.Top, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
  }

  static Color C(string hex)
  {
    return ColorTranslator.FromHtml("#" + hex);
  }

  static void Tile(Graphics g, RectangleF r, float radius, string color)
  {
    using (var p = Rounded(r, radius))
    using (var b = new SolidBrush(C(color)))
      g.FillPath(b, p);
  }

  static void Label(Graphics g, string s, RectangleF r, int px, string color, bool bold = false, bool center = false)
  {
    using (var b = new SolidBrush(C(color)))
    using (var f = new Font("Microsoft YaHei UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
    using (var fmt = new StringFormat
    {
      Alignment = center ? StringAlignment.Center : StringAlignment.Near,
      LineAlignment = StringAlignment.Center,
      Trimming = StringTrimming.EllipsisCharacter,
      FormatFlags = StringFormatFlags.NoWrap
    }

    )
    {
      if (g.MeasureString(s, f).Width > r.Width + 2 && px > 10)
      {
        Label(g, s, r, px - 1, color, bold, center);
        return;
      }

      g.DrawString(s, f, b, r, fmt);
    }
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    g.ScaleTransform(scale, scale);
    using (var border = new Pen(C("C7B6EA"), 1.4f))
    using (var p = Rounded(new RectangleF(.8f, .8f, W - 1.6f, height - 1.6f), 15))
      g.DrawPath(border, p);
    Tile(g, new Rectangle(14, 13, 40, 40), 20, "F0E9FF");
    g.DrawImage(portrait, new Rectangle(14, 12, 40, 41), new Rectangle(38, 18, 116, 118), GraphicsUnit.Pixel);
    Label(g, topline, new Rectangle(62, 11, 188, 17), 11, "805BA6", true);
    Label(g, headline, new Rectangle(61, 28, 199, 27), 16, "33254D", true);
    if (magicPage != 0)
      PaintMagic(g);
    else if (home)
    {
      Tile(g, new Rectangle(17, 62, 254, 5), 2.5f, "EEE7F9");
      int i = Rank;
      float pct = i == 4 ? 1 : (stars - limits[i]) / (float)(limits[i + 1] - limits[i]);
      if (life != null)
      {
        int rank = life.Rank;
        pct = rank == 5 ? 1 : (life.magic.affection - Character.ranksAt[rank]) / (float)(Character.ranksAt[rank + 1] - Character.ranksAt[rank]);
      }

      Tile(g, new RectangleF(17, 62, Math.Max(5, 254 * pct), 5), 2.5f, "A783E4");
    }

    if (copy.Length > 0)
      Label(g, magicPage != 0 ? Hint() : copy, new Rectangle(15, home ? 70 : 57, 259, 24), 13, "63587A");
    if (showArt >= 0 && nestArt != null)
      nestArt.Preview(g, showArt, new Rectangle(74, 85, 140, 110));
    for (int i = 0; i < buttons.Count; i++)
    {
      Choice b = buttons[i];
      var r = b.box;
      if (b.tone == 3)
      {
        if (hot == i)
          Tile(g, r, 10, "EDE6FA");
        Label(g, "×", r, 18, "78688D", false, true);
        continue;
      }

      bool lit = stage >= 0 && i == flash;
      bool focus = lit || b.tone == 1;
      string bg = lit ? "BE77E0" : focus ? hot == i ? "6844B7" : "7A53CA" : hot == i ? "E6D9FC" : b.tone == 2 ? "FFEEE8" : "F2EEFA";
      Tile(g, r, 9, bg);
      Label(g, b.text, r, 13, focus ? "FFFFFF" : b.tone == 2 ? "934840" : "523B81", true, true);
    }
  }

  void Present(string title, string caption, string[] choices, int cols, Action<int> action, int duration = 30000, bool main = false, string subtitle = null)
  {
    LeaveMagic();
    showArt = -1;
    stage = -1;
    flash = -1;
    hot = -1;
    invite = false;
    home = main;
    headline = title;
    copy = caption;
    topline = subtitle ?? ("小白   ·   " + Status);
    choose = action;
    expire = Now + duration;
    buttons.Clear();
    int y = main ? 100 : caption.Length > 0 ? 89 : 62;
    int gap = 7;
    int bw = (256 - (cols - 1) * gap) / cols;
    for (int z = 0; z < choices.Length; z++)
    {
      int k = z;
      buttons.Add(new Choice { box = new Rectangle(16 + (z % cols) * (bw + gap), y + (z / cols) * 42, bw, 35), text = choices[z], action = delegate
      {
        choose(k);
      }, tone = (main && z == 1) ? 2 : (!main && cols == 2 && z == 0 ? 1 : 0) });
    }

    buttons.Add(new Choice { box = new Rectangle(251, 11, 25, 25), text = "×", action = CloseCard, tone = 3 });
    height = y + ((choices.Length + cols - 1) / cols) * 42 + 9;
    Position();
    Invalidate();
    if (!Visible)
      Show();
  }

  internal void CloseCard()
  {
    atHome = false;
    showArt = -1;
    LeaveMagic();
    if (Visible)
      Hide();
    stage = -1;
    invite = false;
    hot = -1;
  }

  void React(Mode m, int duration = 5000)
  {
    motion = m;
    actionEnd = Now + duration;
    revision++;
  }

  internal Mode Reaction(long now)
  {
    return now < actionEnd ? motion : Mode.None;
  }

  internal void Reset()
  {
    CloseCard();
    motion = Mode.None;
    actionEnd = 0;
    Schedule(Now);
  }

  internal void Home()
  {
    atHome = false;
    Schedule(Now);
    string sub = focusEnd > Now ? "专注还剩 " + FocusText + "，今天也辛苦啦。" : Rank == 4 ? "已经是最默契的星辰搭档啦。" : "再收集 " + (limits[Rank + 1] - stars) + " 颗星，就能成为「" + levels[Rank + 1] + "」";
    if (life != null && focusEnd <= Now)
    {
      int i = life.Rank;
      sub = i == 5 ? "永恒伙伴   ·   好感 " + life.magic.affection + "   ·   魔力 " + life.magic.mana : "好感 " + life.magic.affection + "/" + Character.ranksAt[i + 1] + "   ·   下一级「" + Character.ranks[i + 1] + "」";
    }

    var items = new[]
    {
      "摸摸头",
      "喂草莓蛋糕",
      "抽星愿签",
      "石头剪刀布",
      "星光记忆",
      "专注陪伴",
      "龙族魔法",
      "魔力与好感",
      "更多魔法",
      "小白日常",
      "成长衣橱",
      "聊聊天",
      "月光小窝",
      "陪伴设置"
    };
    Present("想一起做点什么？", sub, items, 2, Launch, 30000, true);
    buttons[6].tone = 1;
    buttons[11].tone = 1;
    Invalidate();
  }

  void Award(int n)
  {
    if (dragon != null)
      dragon.book.Gain(2 * n);
    stars = Math.Min(99999, stars + n);
    Save();
  }

  string Pick(params string[] lines)
  {
    return lines[random.Next(lines.Length)];
  }

  void Result(string a, string b, int again, string next = "再来一次", int duration = 12000)
  {
    Present(a, b, new[] { next, "技能菜单" }, 2, delegate (int k)
    {
      if (k == 0)
        Launch(again);
      else
        Home();
    }, duration);
  }

  internal void Launch(int k)
  {
    if (k >= 0 && k < 6 && Interacted != null)
      Interacted(Basics[k]);
    Schedule(Now);
    if (k == 6)
    {
      MagicHome();
      return;
    }

    if (k == 7)
    {
      MagicDetail();
      return;
    }

    if (k == 8)
    {
      AdditionalSpells();
      return;
    }

    if (k == 9)
    {
      DailyPage();
      return;
    }

    if (k == 10)
    {
      Growth();
      return;
    }

    if (k == 11)
    {
      openChat();
      return;
    }

    if (k == 12)
    {
      if (openNest != null)
        openNest();
      return;
    }

    if (k == 13)
    {
      if (openNature != null)
        openNature();
      return;
    }

    if (k == 0)
    {
      if (dragon != null)
      {
        dragon.Affection(Now);
        cast(Spell.Cuddle);
      }

      Award(1);
      React(Mode.Pat);
      Result(Pick("嘿嘿，摸到我的呆毛了！", "再往左一点点……嗯！", "龙角也要轻轻摸哦。"), Rank >= 2 ? "尾巴自己摇起来了……  +1 星" : "这份好心情分你一半。  +1 星", 0, "再摸一下");
    }
    else if (k == 1)
    {
      Award(2);
      React(Mode.Cake);
      Result(Pick("唔，奶油沾到嘴角啦。", "这一口有两颗草莓！", "最大的草莓留给你。"), "草莓蛋糕补充了魔力。  +2 星", 1, "再分一块");
    }
    else if (k == 2)
    {
      bool rare = random.Next(8) == 0;
      React(Mode.Star);
      Award(rare ? 5 : 1);
      Result(rare ? "稀有签 · 双星同辉" : "星愿签 · " + Pick("月光", "晴空", "流萤", "晚风", "微光"), rare ? "接住这颗许愿星！  +5 星" : Pick("先做最小的一步，剩下的我陪你。", "今天适合把灵感写下来。", "别忘记夸夸刚才的自己。", "放松肩膀，让眼睛看看远处。", "卡住时，试试从结果往回想。") + "  +1 星", 2, "再抽一签");
    }
    else if (k == 3)
    {
      opponent = random.Next(3);
      React(Mode.Think, 12000);
      Present("石头、剪刀、布！", "我已经选好了。你赢过我 " + wins + " 次。", moves, 3, Throw);
    }
    else if (k == 4)
    {
      sequence.Clear();
      level = 3;
      Memory();
    }
    else if (k == 5)
    {
      if (focusEnd > Now)
      {
        Present("还剩 " + FocusText, "这段时间我会安静陪你。", new[] { "继续专注", "提前结束" }, 2, delegate (int i)
        {
          if (i == 1)
          {
            focusEnd = 0;
            Schedule(Now);
          }

          CloseCard();
        });
      }
      else
      {
        Present("想一起专注多久？", "计时期间会暂停主动邀请。", new[] { "10 分钟", "25 分钟", "45 分钟" }, 3, delegate (int i)
        {
          int n = new[]
          {
            10,
            25,
            45
          }[i];
          focusEnd = Now + n * 60000L;
          Schedule(focusEnd);
          React(Mode.Pat, 3200);
          Present("开始啦，陪你 " + n + " 分钟", "结束后我会捧一颗星星来找你。", new string[0], 1, null, 4000);
        });
      }
    }
  }

  internal static int Score(int me, int dragon)
  {
    return (dragon - me + 3) % 3;
  }

  void Throw(int me)
  {
    int result = Score(me, opponent);
    if (result == 1)
      wins++;
    int n = result == 1 ? 3 : 1;
    Award(n);
    React(result == 1 ? Mode.Happy : result == 0 ? Mode.Pat : Mode.Star);
    Result(result == 1 ? "你赢啦！" : result == 0 ? "咦，心有灵犀！" : "嘿嘿，这局我赢啦！", "你出" + moves[me] + "，我出" + moves[opponent] + "。  +" + n + " 星", 3, "再比一局");
  }

  void Memory()
  {
    while (sequence.Count < level)
      sequence.Add(random.Next(3));
    React(Mode.Star, 3000);
    Present("记住亮起的顺序", "一共 " + level + " 下，等我闪完再点哦。", symbols, 3, Tap, 55000);
    stage = 0;
    at = 0;
    memoryStart = Now + 550;
  }

  void Tap(int i)
  {
    if (stage != 1)
      return;
    flash = i;
    flashEnd = Now + 230;
    if (sequence[at] != i)
    {
      string answer = String.Join(" · ", sequence.ConvertAll(j => symbols[j]).ToArray());
      React(Mode.Pat);
      Result("差一点！再试试？", answer, 4, "重新挑战");
      return;
    }

    at++;
    if (at == level)
    {
      best = Math.Max(best, level);
      Award(level);
      React(Mode.Happy, 3000);
      string msg = "最佳 " + best + " 步   ·   本轮 +" + level + " 星";
      if (level == 7)
        Result("七步全中！星光大师！", msg, 4, "重新开始");
      else
        Present("全对！还能再多记一步吗？", msg, new[] { "挑战 " + (level + 1) + " 步", "技能菜单" }, 2, delegate (int k)
        {
          if (k == 0)
          {
            level++;
            Memory();
          }
          else
            Home();
        });
    }
    else
    {
      copy = "已记对 " + at + " / " + level + " 步";
      Invalidate();
    }
  }

  void MemoryTick(long now)
  {
    if (stage == 0 && now >= memoryStart)
    {
      long dt = now - memoryStart;
      int j = (int)(dt / 830);
      if (j >= level)
      {
        stage = 1;
        flash = -1;
        headline = "轮到你啦！";
        copy = "按刚才的顺序点亮它们。";
        Invalidate();
      }
      else
      {
        int next = dt % 830 < 570 ? sequence[j] : -1;
        if (next != flash)
        {
          flash = next;
          copy = "第 " + (j + 1) + " 下  /  共 " + level + " 下";
          Invalidate();
        }
      }
    }
    else if (stage == 1 && flash >= 0 && now >= flashEnd)
    {
      flash = -1;
      Invalidate();
    }
  }

  internal void Visit()
  {
    int k;
    do
    {
      k = random.Next(6);
    }
    while (k == lastInvite);
    if (life != null && random.Next(3) == 0)
    {
      int preferred = Array.IndexOf(Basics, life.Favorite);
      if (preferred >= 0 && preferred < 5 && preferred != lastInvite)
        k = preferred;
    }

    lastInvite = k;
    string[] lines =
    {
      "呆毛翘起来了，帮我理理？",
      "可以分我一口蛋糕吗？",
      "刚捡到一颗星星！",
      "忙完这一步，猜个拳？",
      "记得住我的星光暗号吗？",
      "陪我看一眼远处吧。"
    };
    string[] yes =
    {
      "摸摸头",
      "分一块",
      "许个愿",
      "来一局",
      "试试看",
      "一起休息"
    };
    React(k == 0 ? Mode.Pat : k == 2 || k == 4 ? Mode.Star : Mode.Ask, 4000);
    Present(lines[k], "", new[] { yes[k], "下次吧" }, 2, delegate (int i)
    {
      if (i == 1)
      {
        actionEnd = 0;
        CloseCard();
        return;
      }

      if (k == 5)
      {
        Award(2);
        React(Mode.Pat, 4200);
        Present("慢慢呼吸，眨眨眼。", "我会在这儿陪着你。  +2 星", new string[0], 1, null, 6500);
      }
      else
        Launch(k);
    }, 12000, false, "小白   ·   悄悄来访");
    invite = true;
    Schedule(Now);
  }

  internal bool Eligible(long now, Mode state, bool safe)
  {
    return pace != 0 && focusEnd == 0 && snooze <= now && safe && !Visible && actionEnd <= now && state != Mode.Ask && state != Mode.Fail && state != Mode.Happy;
  }

  internal void Tick(long now, Mode task, bool safe)
  {
    if (Visible)
    {
      MagicTick(now);
      MemoryTick(now);
      if (now >= expire || (invite && (task == Mode.Ask || task == Mode.Fail)))
      {
        CloseCard();
        if (task == Mode.Ask || task == Mode.Fail)
          actionEnd = 0;
      }
    }

    if (focusEnd > 0 && now >= focusEnd && !Visible && safe && task != Mode.Ask && task != Mode.Fail)
    {
      focusEnd = 0;
      Schedule(now);
      Award(5);
      React(Mode.Star, 5900);
      Present("这一轮专注完成啦！", "收好这 5 颗星，休息一下吧。", new[] { "再来一轮", "知道啦" }, 2, delegate (int k)
      {
        if (k == 0)
          Launch(5);
        else
          CloseCard();
      }, 16000);
      return;
    }

    if (now < nextVisit)
      return;
    Schedule(now);
    if (Eligible(now, task, safe) && random.Next(100) < chance[pace] && Quiet.Available())
    {
      // Occasionally replace an idle invitation with a silent nuzzle. No
      // extra timer, no free progress and no interruption to work states.
      int warmth = dragon == null ? 0 : dragon.book.affection;
      if (task == Mode.None && warmth >= 5 && random.Next(100) < (warmth >= 30 ? 40 : warmth >= 15 ? 30 : 20))
        cast(Spell.Cuddle);
      else
        Visit();
    }
  }

  internal void ClickAway(Point p)
  {
    if (Visible && !Bounds.Contains(p))
      CloseCard();
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
      portrait.Dispose();
    base.Dispose(disposing);
  }
}
