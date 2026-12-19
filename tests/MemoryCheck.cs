using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

// Real edit controls on a separate, noninteractive window desktop. No global
// keystrokes, default-desktop interaction, audio, Codex messages or user settings.
class MemoryCheck
{
  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, uint flags, uint access, IntPtr security);
  [DllImport("user32.dll", SetLastError = true)]
  static extern bool SetThreadDesktop(IntPtr h);
  [DllImport("user32.dll")]
  static extern bool CloseDesktop(IntPtr h);
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern IntPtr GetFocus();
  [DllImport("user32.dll")]
  static extern IntPtr GetActiveWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  static extern IntPtr SendMessage(IntPtr h, int code, IntPtr w, IntPtr l);
  static int n;
  static void OK(bool success, string label)
  {
    if (!success)
      throw new Exception(label + " (active=" + GetActiveWindow() + ",fg=" + GetForegroundWindow() + ",focus=" + GetFocus() + ")");
    n++;
    Console.WriteLine(label + " PASS");
  }

  static object Read(object o, string k)
  {
    return o.GetType().GetField(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(o);
  }

  static void Set(object o, string k, object value)
  {
    o.GetType().GetField(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).SetValue(o, value);
  }

  static object Call(object o, string k, params object[] args)
  {
    return o.GetType().GetMethod(k, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).Invoke(o, args);
  }

  static void Pump(int ms = 42)
  {
    var watch = Stopwatch.StartNew();
    do
    {
      Application.DoEvents();
      Thread.Sleep(6);
    }
    while (watch.ElapsedMilliseconds < ms);
  }

  static void WaitReply(ChatWindow w)
  {
    var sw = Stopwatch.StartNew();
    while ((bool)Read(w, "busy") && sw.ElapsedMilliseconds < 43000)
      Pump(30);
    Pump();
    OK(!(bool)Read(w, "busy"), "completed");
  }

  static void Click(Control c, int ms = 83)
  {
    if (c.FindForm() == null || c.IsDisposed || !c.Enabled)
      throw new Exception("target");
    // WinForms posts focus callbacks to this same thread. Make sure they run
    // between mouse-down and mouse-up, just as on the user's desktop.
    int clicks = 0;
    EventHandler hit = delegate
    {
      clicks++;
    };
    c.Click += hit;
    SendMessage(c.Handle, 0x201, (IntPtr)1, (IntPtr)0x00050005);
    if (ms > 0)
      Pump(ms);
    if (c is ButtonBase && (!c.Capture || !c.Focused))
      throw new Exception("premature blur " + c.Text);
    SendMessage(c.Handle, 0x202, IntPtr.Zero, (IntPtr)0x00050005);
    Pump();
    c.Click -= hit;
    if (c is ButtonBase && clicks != 1)
      throw new Exception("click count " + c.Text + " " + clicks);
  }

  delegate bool EnumProc(IntPtr h, IntPtr unused);
  [DllImport("user32.dll")]
  static extern bool EnumThreadWindows(uint thread, EnumProc cb, IntPtr data);
  [DllImport("kernel32.dll")]
  static extern uint GetCurrentThreadId();
  static ContextMenuStrip Menu()
  {
    ContextMenuStrip menu = null;
    EnumThreadWindows(GetCurrentThreadId(), delegate (IntPtr h, IntPtr ignored)
    {
      var form = Control.FromHandle(h) as ContextMenuStrip;
      if (form != null && form.Visible)
        menu = form;
      return true;
    }, IntPtr.Zero);
    return menu;
  }

  static void Choose(ContextMenuStrip menu, int k)
  {
    var item = menu.Items[k];
    Rectangle r = item.Bounds;
    var p = new IntPtr(((r.Y + r.Height / 2) << 16) | (r.X + r.Width / 2));
    SendMessage(menu.Handle, 0x200, IntPtr.Zero, p);
    Pump(24);
    SendMessage(menu.Handle, 0x201, (IntPtr)1, p);
    Pump(51);
    SendMessage(menu.Handle, 0x202, IntPtr.Zero, p);
    Pump(95);
    if (menu.Visible)
      throw new Exception("menu stayed open " + k);
  }

  static void Logic(string scratch, string root, Character c)
  {
    DateTime today = new DateTime(2026, 12, 31, 10, 5, 0);
    var a = HeartNote.Detect("我明天要去面试", today);
    OK(a.date == new DateTime(2027, 1, 1) && a.topic == "面试", "relative tomorrow and year rollover");
    OK(HeartNote.Detect("下周一参加考试", today).date == new DateTime(2027, 1, 4) && HeartNote.Detect("我1月15日答辩", today).date == new DateTime(2027, 1, 15), "weekday and dates");
    foreach (var q in new[]
    {
      "我明天面试取消了",
      "我明天有考试吗？",
      "我朋友明天面试",
      "我明天可能出差",
      "明天和后天都有考试",
      "请记住我喜欢葡萄",
      "2月30号考试",
      "明天面试怎么准备",
      "我不喜欢你吗",
      "我喜欢的密码是0000",
      "我昨天喜欢看晚霞"
    }

    )
      OK(HeartNote.Detect(q, today) == null, "skip " + q);
    var m = new Memories(scratch);
    OK(m.Remember(a.Saved) && m.notes.Count == 1 && a.Exists(new Memories(scratch)), "reopen approved event");
    var bytes = File.ReadAllBytes(Path.Combine(scratch, "memories.bin"));
    OK(!System.Text.Encoding.UTF8.GetString(bytes).Contains("面试"), "protected store");
    OK(HeartNote.Visit(m, today, c) == "", "never early");
    c.save.Set("checkIn", false);
    OK(HeartNote.Visit(m, today.AddDays(1), c) == "", "respect switch");
    c.save.Set("checkIn", true);
    OK(HeartNote.Visit(m, today.AddDays(1).AddHours(9), c).Contains("面试"), "evening check-in");
    m = new Memories(scratch);
    OK(HeartNote.Visit(m, today.AddDays(2), c) == "" && a.Exists(m) && m.Erase(-1), "once across launches");
    m.Remember(a.Saved);
    OK(HeartNote.Visit(m, today.AddDays(4), c) == "" && m.Erase(-1), "skip stale");
    var d = new Dialogue(c, m, new LocalBrain(root), null);
    OK(d.Local("记住我明天有考试").Contains("记住啦") && m.notes[0].Contains("约定") && d.Local("我的约定").Contains("考试"), "explicit future event");
    OK(d.Local("忘记1").Contains("已经") && HeartNote.Due(m, DateTime.Now.AddDays(1)) < 0, "deleted does not resurface");
    var seen = new System.Collections.Generic.HashSet<string>();
    for (int i = 0; i < 4; i++)
    {
      c.SetNature(i);
      c.magic.affection = 0;
      var first = c.Hello;
      seen.Add(first);
      c.magic.affection = 57;
      OK(c.Hello != first && d.Prompt("你好").Contains(Character.tones[i]), "personality and affinity " + i);
    }

    OK(seen.Count == 4 && new Profile(scratch).Num("nature") == 3, "distinct and persistent");
    c.SetNature(0);
    c.magic.affection = 0;
    c.Together(today);
    c.Together(today.AddMinutes(5));
    c.Together(today.AddDays(1));
    OK(c.UsualBand < 0 && c.save.Num("band.1") == 2, "one mark per band per day");
    c.Together(today.AddDays(2));
    OK(c.UsualBand == 1 && c.Routine.Contains("上午"), "habit");
    c.save.Set("learnBands", false);
    c.Together(today.AddDays(3));
    OK(c.UsualBand < 0 && c.save.Num("band.1") == 3, "learning disabled");
    c.ForgetBands();
    c.save.Set("learnBands", true);
    OK(c.UsualBand < 0 && c.save.Num("band.1") == 0, "reset");
    c.save.Set("route", 2);
    c.save.Flush(true);
  }

  static void Exercise(string dir, string root)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Application.EnableVisualStyles();
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    Application.SetCompatibleTextRenderingDefault(false);
    string scratch = Path.Combine(dir, "Buttons-" + Guid.NewGuid().ToString("N"));
    var profile = new Profile(scratch);
    profile.Set("route", 1);
    profile.Flush(true);
    var life = new Character(profile, new MagicBook(null), 0);
    Logic(scratch, root, life);
    var d = new Dialogue(life, new Memories(scratch), new LocalBrain(root), null);
    using (var skin = new Skin())
    using (var w = new ChatWindow(d, skin, 1.5f, new Rectangle(1200, 350, 189, 210)))
    {
      w.Show();
      w.Activate();
      Pump(120);
      var input = (ChatEntry)Read(w, "input");
      var send = (Button)Read(w, "send");
      var accept = (Button)Read(w, "acceptNote");
      var skip = (Button)Read(w, "skipNote");
      var nature = (Button)Read(w, "nature");
      var label = (Label)Read(w, "offerNote");
      var feed = (MessageFeed)Read(w, "messages");
      Click(nature);
      var popup = Menu();
      OK(popup != null && popup.Items.Count >= 8, "settings menu");
      Choose(popup, 2);
      OK(life.Nature == 2 && input.Focused, "pick personality");
      input.Text = "我明天有一场面试";
      Click(send);
      OK(feed.Last.Contains("面试") && label.Text.Contains("面试") && accept.Visible && d.memory.notes.Count == 0 && input.Focused, "nothing saved before consent");
      using (var b = new Bitmap(w.Width, w.Height))
      {
        w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height));
        b.Save(Path.Combine(dir, "offer-chat.png"), System.Drawing.Imaging.ImageFormat.Png);
      }

      Click(skip);
      OK(!accept.Visible && d.memory.notes.Count == 0, "decline");
      input.Text = "我明天有面试";
      Click(send);
      input.Text = "原来的草稿";
      input.Select(1, 2);
      Click(accept);
      OK(!accept.Visible && d.memory.notes.Count == 1 && d.memory.notes[0].Contains("面试") && input.Focused && input.Text == "原来的草稿" && input.SelectionStart == 1 && input.SelectionLength == 2, "consent preserves draft");
      input.Text = "我喜欢喝奶茶";
      Click(send);
      OK(accept.Visible && d.memory.notes.Count == 1, "preference proposal");
      Click(accept);
      OK(d.memory.notes.Count == 2 && d.Local("我喜欢喝什么？").Contains("奶茶"), "preference recall");
      var route = (ChatRoute)Read(w, "route");
      route.select = ChatPath.Automatic;
      route.host = new OnlineHost("unused", () => true);
      var req = route.Prepare("昨天有故事吗");
      OK(req.style == life.StyleText && !req.cloudPrompt.Contains("面试") && !req.cloudPrompt.Contains("奶茶") && !req.style.Contains("奶茶"), "fixed tone, no notes in cloud");
      OK(d.memory.Erase(-1), "clean test notes");
      w.Close();
      Pump();
    }
  }

  static int Main(string[] args)
  {
    var h = CreateDesktop("XiaobaiCheck" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, 0, 0x00c7, IntPtr.Zero);
    if (h == IntPtr.Zero)
    {
      Console.WriteLine("desktop creation " + Marshal.GetLastWin32Error());
      return 2;
    }

    int result = 1;
    try
    {
      Thread ui = new Thread(delegate ()
      {
        try
        {
          if (!SetThreadDesktop(h))
            throw new Exception("desktop isolation " + Marshal.GetLastWin32Error());
          Exercise(args[0], args[1]);
          Console.WriteLine("ALL " + n);
          result = 0;
        }
        catch (Exception err)
        {
          Console.WriteLine(err);
        }
      });
      ui.SetApartmentState(ApartmentState.MTA);
      ui.Start();
      ui.Join();
    }
    finally
    {
      CloseDesktop(h);
    }

    return result;
  }
}
