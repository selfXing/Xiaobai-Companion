using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

static class Companion
{
  internal delegate bool Callback(IntPtr hwnd, IntPtr data);
  [DllImport("user32.dll")]
  static extern bool EnumWindows(Callback cb, IntPtr data);
  [DllImport("user32.dll")]
  static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
  [DllImport("user32.dll")]
  static extern int GetWindowLong(IntPtr hwnd, int key);
  [DllImport("user32.dll")]
  internal static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")]
  internal static extern short GetAsyncKeyState(int v);
  [DllImport("user32.dll")]
  internal static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [DllImport("dwmapi.dll")]
  static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);
  internal sealed class Target
  {
    public IntPtr window;
    public int pid;
    public Rectangle bounds;
    public long seen;
    public Mode status;
    public Rectangle controls, pills;
    public int dpi = 144;
    public bool editing, inputFocused, solo;
    public override string ToString()
    {
      return window + " " + bounds;
    }
  }

  internal static bool Visible(IntPtr h)
  {
    int v;
    return IsWindowVisible(h) && DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v == 0;
  }

  [DllImport("user32.dll")]
  static extern uint GetDpiForWindow(IntPtr h);
  static volatile bool seenName;
  internal static Target Find()
  {
    Target found = null;
    EnumWindows(delegate (IntPtr h, IntPtr data)
    {
      // Only inspect topmost, tool-style ChatGPT overlay windows.
      if ((GetWindowLong(h, -20) & 0x88) != 0x88 || !Visible(h))
        return true;
      try
      {
        int pid;
        GetWindowThreadProcessId(h, out pid);
        using (var process = Process.GetProcessById(pid))
          if (process.ProcessName != "ChatGPT" && process.ProcessName != "Codex")
            return true;
        var root = AutomationElement.FromHandle(h);
        var filter = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        var cache = new CacheRequest
        {
          TreeScope = TreeScope.Element,
          AutomationElementMode = AutomationElementMode.None
        };
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.ClassNameProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.HasKeyboardFocusProperty);
        cache.Add(AutomationElement.NameProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        AutomationElementCollection elements;
        using (cache.Activate())
        {
          elements = root.FindAll(TreeScope.Descendants, filter);
        }

        var foundPet = new Target
        {
          window = h,
          pid = pid,
          dpi = Math.Max(96, (int)GetDpiForWindow(h)),
          status = Mode.None
        };
        foreach (AutomationElement element in elements)
        {
          var c = element.Cached;
          var kind = c.ControlType;
          if (kind == ControlType.Edit)
          {
            if (c.HasKeyboardFocus)
              foundPet.inputFocused = foundPet.editing = true;
            continue;
          }

          string css = c.ClassName ?? "";
          if (kind == ControlType.Image && css.Contains("sr-only"))
          {
            string s = c.Name.Trim().ToLowerInvariant();
            if (s == "等待输入" || s == "需要输入" || s == "等待确认" || s == "需要你输入" || s == "needs input" || s == "需要操作" || s == "等待你的输入" || s == "需要回复" || s == "需输入")
              foundPet.status = Mode.Ask;
            else if (foundPet.status != Mode.Ask && (s == "已阻止" || s == "已受阻" || s == "受阻" || s == "失败" || s == "blocked" || s == "出错"))
              foundPet.status = Mode.Fail;
            else if ((foundPet.status == Mode.None || foundPet.status == Mode.Happy) && (s == "正在运行" || s == "运行中" || s == "running"))
              foundPet.status = Mode.Think;
            else if (foundPet.status == Mode.None && (s == "就绪" || s == "已就绪" || s == "ready" || s == "准备就绪" || s == "已完成"))
              foundPet.status = Mode.Happy;
            continue;
          }

          bool avatar = kind == ControlType.Image && css.Contains("codex-avatar-button");
          bool controls = kind == ControlType.Group && css.Contains("controls-") && css.Contains("barMaterial-");
          bool stack = kind == ControlType.List && (css.Contains("relative max-w-full shrink-0") || c.Name == "动态通知" || c.Name == "Activity notifications");
          if (!avatar && !controls && !stack)
            continue;
          var r = c.BoundingRectangle;
          if (r.IsEmpty || r.Width < 5 || r.Height < 3)
            continue;
          var rect = new Rectangle((int)r.Left, (int)r.Top, (int)r.Width, (int)r.Height);
          if (avatar)
          {
            string name = c.Name;
            if (c.IsOffscreen)
              continue;
            bool renamed = name == "小白" || name.StartsWith("小白 ") || name.EndsWith(" 小白");
            if (renamed)
              seenName = true;
            // An open desktop window may keep the previous label until its first refresh.
            if (!renamed && (seenName || !(name == "GPT 娘" || name.StartsWith("GPT 娘 ") || name.EndsWith(" GPT 娘"))))
              continue;
            if (r.Width < 30 || r.Width > 800 || Math.Abs(r.Width / r.Height - 192.0 / 208) > .055)
              continue;
            foundPet.bounds = rect;
          }
          else if (controls)
            foundPet.controls = rect;
          else if (stack)
            foundPet.pills = rect;
        }

        if (!foundPet.bounds.IsEmpty)
        {
          var r = foundPet.bounds;
          if (!foundPet.controls.IsEmpty)
          {
            var z = foundPet.controls;
            if (z.Height > foundPet.dpi * .68 || z.Top < r.Bottom - 8 || z.Top > r.Bottom + foundPet.dpi * .75 || z.Width > 6 * foundPet.dpi)
              foundPet.editing = true;
          }

          if (!foundPet.pills.IsEmpty)
          {
            var z = foundPet.pills;
            if (z.Width > 7 * foundPet.dpi || z.Right < r.Left || z.Left > r.Right || (z.Bottom > r.Top + 3 && z.Top < r.Bottom - 3))
              foundPet.pills = Rectangle.Empty;
          }

          foundPet.seen = time.ElapsedMilliseconds;
          found = foundPet;
          return false;
        }
      }
      catch (Exception)
      {
      }

      return true;
    }, IntPtr.Zero);
    return found;
  }

  internal static readonly Stopwatch time = Stopwatch.StartNew();
  internal static volatile Target target, located;
  internal static bool trackHost;
  internal static volatile bool near, done;
  static readonly AutoResetEvent relocated = new AutoResetEvent(false);
  static long pollUntil;
  internal static void RefreshAfterDrag()
  {
    Interlocked.Exchange(ref pollUntil, time.ElapsedMilliseconds + 1320);
    relocated.Set();
  }

  internal static void Locate()
  {
    while (!done)
    {
      Target t = Find();
      if (t == null && located != null && time.ElapsedMilliseconds - located.seen < 1100 && Visible(located.window))
      {
        relocated.WaitOne(100);
        continue;
      }

      located = t;
      relocated.WaitOne(time.ElapsedMilliseconds < Interlocked.Read(ref pollUntil) ? 45 : t == null ? 1050 : near ? 355 : 560);
    }
  }

  // Clockwise, frame zero at twelve o'clock. A small hysteresis avoids jitter.
  internal static int Look(Rectangle r, Point p, int prior, double radius)
  {
    if (r.Contains(p))
      return -1;
    double dx = p.X - (r.Left + r.Width / 2.0), dy = p.Y - (r.Top + r.Height * 0.434);
    double d = r.Height * (radius + (prior >= 0 ? .12 : 0));
    if (dx * dx + dy * dy > d * d)
      return -1;
    double a = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
    if (prior >= 0 && Math.Abs((a - prior * 22.5 + 540) % 360 - 180) < 14)
      return prior;
    return ((int)Math.Floor(a / 22.5 + .5)) % 16;
  }

  [STAThread]
  static void Main(string[] args)
  {
    SetProcessDpiAwarenessContext((IntPtr)(-4));
    if (args.Length == 1 && args[0] == "--restore")
    {
      PetMask.Recovery();
      return;
    }

    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    if (args.Length == 2 && args[0] == "--test")
    {
      using (var outp = new StreamWriter(Path.Combine(args[1], "report.txt")))
      {
        Target t = null;
        for (int j = 0; j < 5 && t == null; j++)
        {
          t = Find();
          if (t == null)
            Thread.Sleep(300);
        }

        outp.WriteLine("Live target " + (t == null ? "unavailable" : t.ToString()));
        var r = t == null ? new Rectangle(0, 0, 192, 208) : t.bounds;
        using (var skin = new Skin())
        {
          for (int i = 0; i < 16; i++)
          {
            var p = new Point((int)(r.Left + r.Width * .5 + 1.25 * r.Height * Math.Sin(i * Math.PI / 8)), (int)(r.Top + r.Height * .434 - 1.25 * r.Height * Math.Cos(i * Math.PI / 8)));
            int n = Look(r, p, -1, 2);
            outp.WriteLine(i + " => " + n);
            using (var image = skin.Render(n, r.Size))
              if (i % 4 == 0)
                image.Save(Path.Combine(args[1], "direction" + n + ".png"));
          }

          outp.WriteLine("exit=" + Look(r, new Point(r.Left, r.Top - 4 * r.Height), 1, 2) + " hover=" + Look(r, r.Location, 1, 2));
        }
      }

      return;
    }

    bool first;
    using (var guard = new Mutex(true, @"Local\GPTNiangGaze6b26917d", out first))
    {
      if (!first)
        return;
      trackHost = true;
      var worker = new Thread(Locate)
      {
        IsBackground = true
      };
      worker.SetApartmentState(ApartmentState.MTA);
      worker.Start();
      // Restore the persisted privacy choice before starting the watcher.
      using (var gaze = new Gaze())
      {
        new Thread(Activity.Watch)
        {
          IsBackground = true
        }.Start();
        Application.Run();
      }

      done = true;
    }
  }
}

sealed partial class Skin : IDisposable
{
  Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("sprites");
  Bitmap atlas;
  Stream jobs = Assembly.GetExecutingAssembly().GetManifestResourceStream("actions");
  Stream anim = Assembly.GetExecutingAssembly().GetManifestResourceStream("play");
  Bitmap play;
  Bitmap acts;
  public Skin()
  {
    atlas = new Bitmap(stream);
    acts = new Bitmap(jobs);
    play = new Bitmap(anim);
  }

  public Bitmap Render(int n, Size size)
  {
    if (n == 112)
      n = 64;
    var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
    using (var g = Graphics.FromImage(b))
    {
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.ScaleTransform(size.Width / 192f, size.Height / 208f);
      // Keep all pixels outside the artwork fully transparent.
      g.Clear(Color.Transparent);
      if (IsDress(n))
        Dress(g, n);
      else if (n >= 178 && n <= 184)
        DrawExpression(g, n);
      else if (n >= 128)
        PaintDaily(g, n);
      else if (n >= 118)
      {
        // Four gentle head rub offsets on the original eyes-closed pose.
        int x = n - 122;
        g.DrawImage(play, new Rectangle(x, 0, 192, 208), new Rectangle(384, 0, 192, 208), GraphicsUnit.Pixel);
      }
      else if (n >= 113)
      {
        float tuck = (n - 113) / 4f;
        Rectangle source = new Rectangle(384, 0, 192, 208);
        using (var path = new GraphicsPath())
        {
          // Follow the original hem and hem fringe to separate only the
          // visible scales. Clip both source and destination at the seam.
          path.AddPolygon(new[] { new PointF(110, 190), new PointF(114.6f, 188.6f), new PointF(117.6f, 184.7f), new PointF(121.7f, 182.6f), new PointF(122.6f, 180.1f), new PointF(125.6f, 178), new PointF(125.6f, 175), new PointF(127.6f, 171), new PointF(131, 169), new PointF(131, 165), new PointF(127.2f, 158), new PointF(127.5f, 154), new PointF(124.4f, 148), new PointF(127.2f, 146), new PointF(131.5f, 146), new PointF(134.2f, 148.6f), new PointF(141, 149), new PointF(151, 150), new PointF(157, 198), new PointF(110, 198) });
          var state = g.Save();
          g.SetClip(path);
          g.TranslateTransform(-12 * tuck, -1 * tuck);
          g.SetClip(path, CombineMode.Intersect);
          g.DrawImage(play, new Rectangle(0, 0, 192, 208), source, GraphicsUnit.Pixel);
          g.Restore(state);
          g.SetClip(path, CombineMode.Exclude);
          g.DrawImage(play, new Rectangle(0, 0, 192, 208), source, GraphicsUnit.Pixel);
        }
      }
      else if (n >= 64)
        g.DrawImage(atlas, new Rectangle(0, 0, 192, 208), new Rectangle(n % 8 * 192, (n - 64) / 8 * 208, 192, 208), GraphicsUnit.Pixel);
      else if (n >= 52)
        g.DrawImage(play, new Rectangle(0, 0, 192, 208), new Rectangle(n % 4 * 192, (n - 52) / 4 * 208, 192, 208), GraphicsUnit.Pixel);
      else if (n >= 16)
        g.DrawImage(acts, new Rectangle(0, 0, 192, 208), new Rectangle(n % 4 * 192, (n - 16) / 4 * 208, 192, 208), GraphicsUnit.Pixel);
      else
        g.DrawImage(atlas, new Rectangle(0, 0, 192, 208), new Rectangle(n % 8 * 192, (9 + n / 8) * 208, 192, 208), GraphicsUnit.Pixel);
    }

    Shade(b, n);
    if (ornament != 0)
      using (var g = Graphics.FromImage(b))
      {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size.Width / 192f, size.Height / 208f);
        HairAdornment(g, n);
      }

    return b;
  }

  public Icon Tray()
  {
    using (var b = atlas.Clone(new Rectangle(46, 20, 100, 100), PixelFormat.Format32bppArgb))
    using (var small = new Bitmap(b, 48, 48))
    {
      var ptr = small.GetHicon();
      try
      {
        using (var icon = Icon.FromHandle(ptr))
          return (Icon)icon.Clone();
      }
      finally
      {
        DestroyIcon(ptr);
      }
    }
  }

  [DllImport("user32.dll")]
  static extern bool DestroyIcon(IntPtr h);
  public void Dispose()
  {
    DisposeExpressions();
    DisposeDaily();
    play.Dispose();
    anim.Dispose();
    acts.Dispose();
    jobs.Dispose();
    atlas.Dispose();
    stream.Dispose();
  }
}

sealed partial class Gaze : PassiveSurface
{
  [StructLayout(LayoutKind.Sequential, Pack = 1)]
  struct Blend
  {
    public byte op, flags, alpha, format;
  }

  [DllImport("user32.dll")]
  static extern bool UpdateLayeredWindow(IntPtr win, IntPtr dc, ref Point loc, ref Size size, IntPtr src, ref Point origin, uint key, ref Blend blend, int flags);
  [DllImport("user32.dll")]
  static extern bool SetWindowPos(IntPtr win, IntPtr after, int x, int y, int w, int h, uint flags);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")]
  static extern bool DeleteObject(IntPtr o);
  protected override CreateParams CreateParams
  {
    get
    {
      var cp = base.CreateParams;
      cp.ExStyle |= 0x80000;
      return cp;
    }
  }

  readonly Skin skin = new Skin();
  readonly PetMask mask = new PetMask();
  readonly NotifyIcon tray = new NotifyIcon();
  readonly ContextMenuStrip menu = new ContextMenuStrip();
  readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
  readonly Bitmap[] frames = new Bitmap[192];
  Rectangle last, paintedBounds;
  int heading = -1, rendered = -1, lastLook = -1;
  double radius = 2;
  bool paused = false;
  static readonly string[] names =
  {
    "托腮思考",
    "敲键盘",
    "执行命令",
    "翻阅文件",
    "查找资料",
    "修复问题",
    "等待确认",
    "完成庆祝",
    "抱尾打盹",
    "任务受阻",
    "摸摸头",
    "草莓蛋糕",
    "星愿魔法"
  };
  public static readonly int[][] timings =
  {
    new[]
    {
      800,
      510,
      180,
      710
    },
    new[]
    {
      170,
      190,
      180,
      200
    },
    new[]
    {
      580,
      330,
      155,
      685
    },
    new[]
    {
      740,
      430,
      245,
      570
    },
    new[]
    {
      495,
      640,
      390,
      450
    },
    new[]
    {
      420,
      165,
      205,
      300
    },
    new[]
    {
      570,
      650,
      230,
      500
    },
    new[]
    {
      225,
      170,
      310,
      395
    },
    new[]
    {
      2100,
      1450,
      3650,
      1690
    },
    new[]
    {
      1,
      1,
      1,
      1
    },
    new[]
    {
      420,
      420,
      850,
      530
    },
    new[]
    {
      550,
      340,
      480,
      800
    },
    new[]
    {
      470,
      450,
      680,
      700
    }
  };
  public static int Frame(Mode m, long ms)
  {
    int[] d = timings[(int)m];
    long i = ms % (d[0] + d[1] + d[2] + d[3]);
    int k = 0;
    while (k < 3 && i >= d[k])
    {
      i -= d[k];
      k++;
    }

    return 16 + 4 * (int)m + k - (m >= Mode.Pat ? 4 : 0);
  }

  Mode preview = Mode.None, playing = Mode.None, previousNative = Mode.None;
  long previewEnd, start, lastAttention, nativeHappy, changeAfter;
  bool nap = true, follow = true;
  internal Mode SelectMode(Mode native, Mode job, long now, bool close)
  {
    if (native != previousNative)
    {
      if (native == Mode.Happy)
        nativeHappy = now + 3300;
      previousNative = native;
    }

    // Only a real interaction or a new task wakes a sleeping companion.
    if (playing == Mode.Sleep && nap && now - lastAttention >= 180000)
      close = false;
    if (job != Mode.None || native == Mode.Ask || native == Mode.Think || native == Mode.Fail || close)
      lastAttention = now;
    if (previewEnd > now)
      return preview;
    if (native == Mode.Ask && job != Mode.Happy)
      return Mode.Ask;
    if (native == Mode.Fail && (job == Mode.None || job == Mode.Happy))
      return Mode.Fail;
    if (job != Mode.None)
      return job;
    if (native == Mode.Think)
      return Mode.Think;
    if (nativeHappy > now && native == Mode.Happy)
      return Mode.Happy;
    if (nap && !close && now - lastAttention >= 180000)
      return Mode.Sleep;
    return Mode.None;
  }

  readonly ToolStripMenuItem watch = new ToolStripMenuItem("识别 Codex 新任务事件")
  {
    Checked = true,
    CheckOnClick = true
  };
  PlayCard card;
  bool lastDown;
  int serial;
  readonly ToolStripMenuItem visits = new ToolStripMenuItem("主动互动");
  readonly ToolStripMenuItem skills = new ToolStripMenuItem("互动技能");
  void SetupPlay()
  {
    card = new PlayCard(skin, Path.Combine(dataHome, "stars.ini"));
    menu.Items.Add(skills);
    string[] titles =
    {
      "摸摸头",
      "喂草莓蛋糕",
      "抽星愿签",
      "石头剪刀布",
      "星光记忆",
      "专注陪伴"
    };
    Action<int> open = delegate (int n)
    {
      if (paused || Companion.target == null)
        return;
      CancelSpells();
      card.Attach(Companion.target);
      previewEnd = 0;
      if (n < 0)
        card.Home();
      else if (n == 6)
        card.Visit();
      else
        card.Launch(n);
    };
    skills.DropDownItems.Add("打开技能面板", null, delegate
    {
      open(-1);
    });
    for (int k = 0; k < 6; k++)
    {
      int j = k;
      skills.DropDownItems.Add(titles[k], null, delegate
      {
        open(j);
      });
    }

    SetupSpells();
    menu.Items.Add(visits);
    visits.DropDownItems.Add("现在来找我", null, delegate
    {
      open(6);
    });
    visits.DropDownItems.Add("安静一小时", null, delegate
    {
      card.Snooze();
    });
    visits.DropDownItems.Add(new ToolStripSeparator());
    string[] rates =
    {
      "关闭",
      "偶尔   ·   每 25 分钟 25%",
      "适中   ·   每 12 分钟 35%",
      "活泼   ·   每 5 分钟 60%"
    };
    for (int k = 0; k < 4; k++)
    {
      int j = k;
      visits.DropDownItems.Add(rates[k], null, delegate
      {
        card.SetPace(j);
      });
    }

    var direct = new ToolStripMenuItem("右键角色打开技能")
    {
      Checked = card.direct,
      CheckOnClick = true
    };
    direct.CheckedChanged += delegate
    {
      card.direct = direct.Checked;
      card.Save();
    };
    menu.Items.Add(direct);
    menu.Opening += delegate
    {
      card.CloseCard();
      skills.Text = "互动技能   ·   " + card.Status;
      skills.Enabled = !paused && Companion.target != null;
      visits.Text = "主动互动   ·   " + (card.focusEnd > 0 ? "专注 " + card.FocusText : card.snooze > Companion.time.ElapsedMilliseconds ? "已静音" : PlayCard.rates[card.pace]);
      visits.DropDownItems[0].Enabled = skills.Enabled;
      for (int k = 0; k < 4; k++)
        ((ToolStripMenuItem)visits.DropDownItems[3 + k]).Checked = card.pace == k;
    };
    menu.Items.Add(new ToolStripSeparator());
  }

  readonly Speech speech = new Speech();
  // Keep the dismissal attached to the job, even if a different job
  // briefly becomes the most recent one. Native-only status is a fallback
  // when the helper launches during a task or event tracking is disabled.
  SpeechTurn activeVoice, previewVoice, shownVoice;
  bool nativeVoice, wasTerminal;
  long silentAt = -1;
  readonly ToolStripMenuItem reopen = new ToolStripMenuItem("恢复本次工作气泡");
  void TrackVoice(SpeechTurn turn, Mode job, Mode native, long now)
  {
    if (turn != null)
    {
      if (nativeVoice && activeVoice != null && !turn.started && !wasTerminal)
        turn.dismissed |= activeVoice.dismissed;
      activeVoice = turn;
      nativeVoice = false;
      silentAt = -1;
      wasTerminal = job == Mode.Happy || job == Mode.Fail;
      return;
    }

    Mode m = job != Mode.None ? job : native;
    if (m == Mode.None || m == Mode.Sleep)
    {
      if (silentAt < 0)
        silentAt = now;
      if (now - silentAt >= 1800)
      {
        activeVoice = null;
        nativeVoice = false;
        wasTerminal = false;
      }

      return;
    }

    bool terminal = m == Mode.Happy || m == Mode.Fail;
    if (activeVoice == null || (wasTerminal && !terminal))
    {
      activeVoice = new SpeechTurn();
      nativeVoice = true;
    }

    wasTerminal = terminal;
    silentAt = -1;
  }

  void RestoreBubble()
  {
    if (shownVoice != null)
      shownVoice.dismissed = false;
  }

  void SetupBubble()
  {
    speech.Dismissed += delegate
    {
      if (personal)
      {
        life.muted = true;
        return;
      }

      if (shownVoice != null)
        shownVoice.dismissed = true;
    };
    reopen.Click += delegate
    {
      RestoreBubble();
    };
    menu.Opening += delegate
    {
      reopen.Available = talk && !paused && shownVoice != null && shownVoice.dismissed;
    };
  }

  bool talk = true, hideButtons = true;
  long restoreUntil;
  readonly string pref;
  void SaveSettings()
  {
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(pref));
      File.WriteAllText(pref, (talk ? "1" : "0") + (hideButtons ? "1" : "0"));
    }
    catch (Exception)
    {
    }
  }

  void ViewSettings()
  {
    try
    {
      if (File.Exists(pref))
      {
        string v = File.ReadAllText(pref);
        if (v.Length == 2)
        {
          talk = v[0] != '0';
          hideButtons = v[1] != '0';
        }
      }
    }
    catch (Exception)
    {
    }

    var line = new ToolStripMenuItem("工作时说一句话")
    {
      CheckOnClick = true,
      Checked = talk
    };
    var bar = new ToolStripMenuItem("隐藏脚下三个图标")
    {
      CheckOnClick = true,
      Checked = hideButtons
    };
    var back = new ToolStripMenuItem("显示原生控件 20 秒");
    SetupBubble();
    line.CheckedChanged += delegate
    {
      talk = line.Checked;
      if (talk)
        RestoreBubble();
      restoreUntil = 0;
      SaveSettings();
    };
    bar.CheckedChanged += delegate
    {
      hideButtons = bar.Checked;
      restoreUntil = 0;
      SaveSettings();
    };
    menu.Opening += delegate
    {
      back.Enabled = Companion.target != null && !Companion.target.solo;
    };
    back.Click += delegate
    {
      restoreUntil = Companion.time.ElapsedMilliseconds + 20000;
    };
    menu.Items.Add(line);
    menu.Items.Add(reopen);
    menu.Items.Add(bar);
    menu.Items.Add(back);
    menu.Items.Add(new ToolStripSeparator());
  }

  public Gaze(string dataDirectory = null)
  {
    dataHome = dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GPTNiangCompanion");
    pref = Path.Combine(dataHome, "appearance.ini");
    profile = new Profile(dataHome);
    dragon = new Dragon(new MagicBook(Path.Combine(dataHome, "magic.ini")));
    FormBorderStyle = FormBorderStyle.None;
    StartPosition = FormStartPosition.Manual;
    AutoScaleMode = AutoScaleMode.None;
    Text = "小白 · 工作伙伴";
    life = new Character(profile, dragon.book, Companion.time.ElapsedMilliseconds);
    SetupResidence();
    SetupPlay();
    ScheduleCharacter();
    SetupGrowth();
    SetupNest();
    ViewSettings();
    var toggle = menu.Items.Add("暂停增强动画");
    EventHandler flip = delegate
    {
      paused = !paused;
      if (paused)
      {
        PauseConversation();
        CloseBed();
      }

      card.Reset();
      CancelSpells();
      dragon.book.Flush(true);
      toggle.Text = paused ? "恢复增强动画" : "暂停增强动画";
      Activity.enabled = !paused && watch.Checked;
    };
    toggle.Click += flip;
    tray.DoubleClick += flip;
    var demo = new ToolStripMenuItem("预览动作");
    menu.Items.Add(demo);
    for (int i = 0; i < 9; i++)
    {
      int j = i;
      demo.DropDownItems.Add(names[j], null, delegate
      {
        if (paused)
          flip(null, EventArgs.Empty);
        CancelSpells();
        previewVoice = new SpeechTurn();
        preview = (Mode)j;
        previewEnd = Companion.time.ElapsedMilliseconds + 5500;
        playing = Mode.None;
        changeAfter = 0;
      });
    }

    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(watch);
    watch.Checked = profile.Yes("watchCodexEvents");
    Activity.enabled = watch.Checked;
    watch.CheckedChanged += delegate
    {
      Activity.enabled = watch.Checked && !paused;
      profile.Set("watchCodexEvents", watch.Checked);
      profile.Flush(true);
    };
    var sleepy = new ToolStripMenuItem("空闲 3 分钟后打盹")
    {
      Checked = true,
      CheckOnClick = true
    };
    sleepy.CheckedChanged += delegate
    {
      nap = sleepy.Checked;
    };
    menu.Items.Add(sleepy);
    var look = new ToolStripMenuItem("空闲时跟随鼠标")
    {
      Checked = true,
      CheckOnClick = true
    };
    look.CheckedChanged += delegate
    {
      follow = look.Checked;
    };
    menu.Items.Add(look);
    var dist = new ToolStripMenuItem("感应距离");
    menu.Items.Add(dist);
    foreach (double value in new double[]
    {
      1.25,
      2,
      3.5,
      6
    }

    )
    {
      double v = value;
      var opt = new ToolStripMenuItem(v.ToString() + " 倍身高");
      opt.Checked = v == radius;
      opt.Click += delegate
      {
        radius = v;
        foreach (ToolStripMenuItem item in dist.DropDownItems)
          item.Checked = item == opt;
      };
      dist.DropDownItems.Add(opt);
    }

    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add("退出工作伙伴", null, delegate
    {
      Application.ExitThread();
    });
    tray.Icon = skin.Tray();
    tray.ContextMenuStrip = menu;
    tray.Text = Text;
    tray.Visible = true;
    timer.Interval = 30;
    timer.Tick += TickGaze;
    timer.Start();
  }

  protected override void OnFormClosed(FormClosedEventArgs e)
  {
    base.OnFormClosed(e);
    if (Companion.trackHost)
      Application.ExitThread();
  }

  void Clear()
  {
    CloseBed();
    flight.active = false;
    life.Clear();
    personal = false;
    CancelSpells();
    ResetPointer();
    mask.Clear();
    speech.HideLine();
    HideActor();
  }

  void HideActor()
  {
    if (Visible)
      Hide();
    heading = rendered = lastLook = -1;
    paintedBounds = Rectangle.Empty;
  }

  void TickGaze(object sender, EventArgs args)
  {
    long now = Companion.time.ElapsedMilliseconds;
    if (Companion.trackHost)
      UpdateHost(now);
    var t = Companion.target;
    if (t == null || now - t.seen > 1900 || (!t.solo && !Companion.Visible(t.window)))
    {
      Clear();
      card.Reset();
      Companion.near = false;
      timer.Interval = 200;
      return;
    }

    RunFlight(t, now);
    Rectangle r = t.bounds;
    if (last != r)
    {
      if (last.Size != r.Size)
        ReleaseFrames();
      rendered = -1;
      last = r;
    }

    var mouse = Cursor.Position;
    bool down = Companion.GetAsyncKeyState(1) < 0 || Companion.GetAsyncKeyState(2) < 0;
    if (card.atHome)
      card.homeAnchor = bed.scene;
    card.Attach(t);
    CheckCapture(mouse, now);
    if (Cinematic(t, now, mouse))
    {
      CloseBed();
      return;
    }

    bool first = down && !lastDown;
    if (down && !lastDown)
      card.ClickAway(mouse);
    lastDown = down;
    Ambient(t, now, mouse, down);
    if (!trip.Active)
    {
      RunDaily(t, now, mouse, down);
      Attend(t, now, mouse, down, first);
    }
    else
      life.Clock(now);
    DisplayGaze(r, mouse, down, now);
  }

  static bool nearActor(Rectangle r, Point p)
  {
    return Rectangle.Inflate(r, 45, 45).Contains(p);
  }

  void DisplayGaze(Rectangle r, Point mouse, bool down, long now)
  {
    var t = Companion.target;
    // Never drop the old mask because the locator published a new target
    // between TickGaze and this call. The next tick will use its new bounds.
    if (t != null && t.bounds != r)
      return;
    bool shielding = Protecting(t, now);
    if (t == null || paused || (t.editing && !shielding) || now < restoreUntil)
    {
      if (paused && tray.Text != "小白 · 已暂停")
      {
        tray.Text = "小白 · 已暂停";
        Text = tray.Text;
      }

      Companion.near = false;
      Clear();
      timer.Interval = 120;
      return;
    }

    bool inside = r.Contains(mouse);
    // Keep the current gaze when the cursor moves onto the actual sprite.
    GentleGaze(r, mouse, now);
    int n = follow ? lastLook : -1;
    Mode native = t.status;
    Mode job = Activity.enabled ? Activity.current : Mode.None;
    TrackVoice(job == Mode.None ? null : Activity.speakingTurn, job, native, now);
    var voice = previewEnd > now ? previewVoice : activeVoice;
    if (voice != shownVoice)
    {
      speech.HideLine();
      shownVoice = voice;
    }

    Mode m = SelectMode(native, job, now, lastLook >= 0 || inside || IsDown);
    Mode task = m;
    bool important = task == Mode.Ask || task == Mode.Fail || native == Mode.Ask || native == Mode.Fail;
    AdvanceSpell(t, r, mouse, now, task, important);
    card.Tick(now, m, !trip.Active && !InsideDialog && !flight.active && !dragon.Active && !down && !IsDown && !Jumping(now) && !menu.Visible && previewEnd <= now && now >= settleUntil && !Rectangle.Inflate(r, 12, 12).Contains(mouse));
    Mode rx = card.Reaction(now);
    if (rx != Mode.None && (m != Mode.Fail && m != Mode.Ask || !card.invite) && previewEnd <= now)
    {
      m = rx;
      if (serial != card.revision)
      {
        serial = card.revision;
        start = now;
        changeAfter = 0;
      }
    }

    if (m != playing && (now >= changeAfter || m == Mode.None || m == Mode.Ask || m == Mode.Fail || m == Mode.Happy || playing == Mode.Sleep || playing == Mode.None))
    {
      playing = m;
      start = now;
      changeAfter = now + 560;
      if (m == Mode.Happy)
        lastAttention = now;
    }

    VisitScene(t, now, task, important, mouse, down);
    performance = new ExpressionFrame();
    string title = playing == Mode.None ? (n < 0 ? "待机" : "看向鼠标") : names[(int)playing];
    if (playing == Mode.Fail)
      n = NativeBase + 40 + Eight(now - start, 140);
    else if (playing == Mode.Sleep)
      n = IdleMotion.Nap(now - start, life.Tempo);
    else if (playing != Mode.None)
      n = Frame(playing, now - start);
    else if (n < 0)
      n = IdleFrame(now);
    Rectangle draw = r;
    bool anim = UseDaily(task, now, important);
    if (now < outfitView && card.Visible && !important && !IsDown)
    {
      n = IdleFrame(now);
      title = "换装试穿";
    }
    else if (anim)
    {
      n = life.Pose(now, n, lastLook);
      title = life.Name;
    }
    else if (playing == Mode.Sleep && life.Rank >= 3 && profile.Yes("habits") && (now - start) % 54000 >= 33500)
    {
      n = 135;
      title = "抱尾入眠";
    }
    else if (Seated(task, r, now))
    {
      n = IdleMotion.Swing(now - perchedAt, life.Tempo);
      title = "坐着晃腿";
    }

    bool magic = !trip.Active && dragon.Active && !menu.Visible && !dragging && !Jumping(now) && !important;
    if (magic)
    {
      n = dragon.Pose(n);
      if (dragon.Grown)
        draw = dragon.Larger(r);
      if (dragon.Title.Length > 0 && !dragon.rhythmOnly)
        title = dragon.Title;
    }

    n = OverlayFrame(n, t, now, ref draw);
    if (flight.active)
    {
      draw = flight.At(now);
      n = flight.Sprite(now);
      title = flight.automatic ? "飞一小段" : "滑翔中";
    }

    tucked = trip.InBed;
    if (trip.Active)
    {
      draw = trip.point;
      n = trip.Pose(now, life.Tempo, out title, ref performance);
      anim = false;
    }

    bool moving = dragging || now < settleUntil || flight.active || trip.Flying;
    title = "小白 · " + (dragging ? "被拎起" : Jumping(now) ? "小跳" : title);
    if (!trip.Active && !moving && !important && !IsDown && !Jumping(now) && !dragon.Casting && !menu.Visible && !card.Visible && now >= previewEnd)
    {
      performance = CurrentFace(now);
      if (performance.pose != 0)
      {
        n = performance.pose;
        title = performance.hearing ? "小白 · 正在听" : performance.voice ? "小白 · 在说话" : "小白 · 聊天中";
      }
    }

    if (card.focusEnd > now)
      title += " · 专注 " + card.FocusText;
    if (tray.Text != title)
    {
      tray.Text = title;
      Text = title;
    }

    Companion.near = lastLook >= 0 || inside || IsDown || moving;
    int interval = nearActor(r, mouse) || IsDown || moving || shielding || Jumping(now) ? 16 : playing != Mode.None ? 32 : 65;
    bool fireworks = !trip.Active && dragon.Festive(now) && !moving && !IsDown && !important && !menu.Visible && !card.Visible;
    if (magic || fireworks)
      interval = dragon.soft ? 46 : dragon.rhythmOnly ? 34 : 22;
    if (performance.pose != 0)
      interval = Math.Min(interval, performance.voice ? 27 : 48);
    if (timer.Interval != interval)
      timer.Interval = interval;
    bool keepList = important && !t.pills.IsEmpty;
    bool inGame = card.Active || card.Reaction(now) != Mode.None;
    if (frames[n] != null && frames[n].Size != draw.Size)
    {
      frames[n].Dispose();
      frames[n] = null;
    }

    if (frames[n] == null)
      frames[n] = skin.Render(n, draw.Size);
    // Never hand back the native avatar on hover. Its own pointer-enter
    // animation would otherwise overwrite the action currently on screen.
    if (!t.solo && !mask.Apply(t, true, hideButtons, talk && !keepList, shielding))
    {
      Clear();
      return;
    }

    // Dismissing a line must not reveal the full original activity stack.
    if (trip.Active || InsideDialog && !keepList)
    {
      speech.HideLine();
    }
    else if (SpokenGesture(r, t.dpi, now, mouse, anim))
    {
    }
    else if (!talk || (voice != null && voice.dismissed) || keepList || inGame || dragon.Casting || menu.Visible || moving || card.focusEnd > now)
      speech.HideLine();
    else
    {
      string hint = Activity.enabled && task == Activity.current && previewEnd <= now ? Activity.phrase : null;
      speech.Tell(r, t.dpi, task, hint, now, mouse);
    }

    heading = n;
    byte alpha = magic ? dragon.Opacity() : (byte)255;
    if (heading != rendered || !Visible || paintedBounds != draw || renderedAlpha != alpha || playedMotion != performance.Key || wasTucked != tucked || tucked && lastBed != bed.scene)
      DrawActor(draw, alpha);
    dragon.horn = !trip.Active && !magic && !moving && !important && !anim && !IsDown && !Jumping(now) && task == Mode.None && now < handGlowEnd ? glowHorn : -1;
    if ((magic || fireworks || dragon.horn >= 0) && Visible)
    {
      dragon.box = draw;
      layers.ShowMagic(dragon, Handle);
    }
    else
      layers.HideAll();
  }

  void DrawActor(Rectangle draw, byte alpha)
  {
    rendered = heading;
    renderedAlpha = alpha;
    playedMotion = performance.Key;
    IntPtr bm;
    wasTucked = tucked;
    lastBed = bed.scene;
    if (tucked || performance.pose != 0)
    {
      using (var temp = GuestPixels(frames[heading], draw))
        bm = temp.GetHbitmap(Color.FromArgb(0));
    }
    else
      bm = frames[heading].GetHbitmap(Color.FromArgb(0));
    var dc = CreateCompatibleDC(IntPtr.Zero);
    var old = SelectObject(dc, bm);
    try
    {
      Point orig = Point.Empty, dest = draw.Location;
      Size size = draw.Size;
      var blend = new Blend
      {
        alpha = alpha,
        format = 1
      };
      if (!Visible)
      {
        Bounds = draw;
        Show();
        SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
      }

      // UpdateLayeredWindow moves the HWND without refreshing Form.Bounds.
      if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref dest, ref size, dc, ref orig, 0, ref blend, 2))
        paintedBounds = draw;
      else
        Clear();
    }
    finally
    {
      SelectObject(dc, old);
      DeleteDC(dc);
      DeleteObject(bm);
    }
  }

  void ReleaseFrames()
  {
    for (int i = 0; i < frames.Length; i++)
    {
      if (frames[i] != null)
        frames[i].Dispose();
      frames[i] = null;
    }
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
    {
      timer.Dispose();
      CloseTalk();
      bed.Dispose();
      nestArt.Dispose();
      if (personalWindow != null && !personalWindow.IsDisposed)
        personalWindow.Dispose();
      dragon.ReleaseTwins();
      life.Close();
      profile.Flush(true);
      dragon.book.Flush(true);
      layers.Dispose();
      ResetPointer();
      card.Dispose();
      speech.Dispose();
      mask.Dispose();
      tray.Visible = false;
      tray.Icon.Dispose();
      tray.Dispose();
      menu.Dispose();
      skin.Dispose();
      ReleaseFrames();
    }

    base.Dispose(disposing);
  }
}
