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
class LiveCheck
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

  sealed class Silence : MemoryStream
  {
    volatile bool finished;
    internal void Finish()
    {
      finished = true;
    }

    internal Silence() : base(new byte[16000 * 2 * 65], false)
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
      if (finished)
        return 0;
      Thread.Sleep(Math.Max(20, Math.Min(120, count / 32)));
      return finished ? 0 : base.Read(buffer, offset, count);
    }
  }

  static void Flow()
  {
    var v = new LiveFlow();
    OK(!v.Active && v.Result("小白", 1, true, 1) == VoiceAction.None, "opt in only");
    v.Start(10);
    OK(v.Result("今天的天气", .99f, false, 20) == VoiceAction.None && v.words == "" && v.Result("小白", .34f, true, 30) == VoiceAction.None, "ignore early talk and low-confidence wake");
    OK(v.Result("小白", .9f, true, 40) == VoiceAction.Wake, "wake");
    v.Go(VoiceStage.Listening, 42);
    v.Result("你好", .9f, false, 50);
    v.Detected(900, "我");
    OK(v.Tick(1240, false, false) == VoiceAction.None, "no early submission");
    v.Result("回来啦", .9f, false, 1330);
    OK(v.Tick(2500, false, false) == VoiceAction.Post && v.words == "你好回来啦", "join then submit once");
    v.Go(VoiceStage.Reading, 2450);
    v.Result("我是小白", .99f, false, 2500);
    OK(v.words == "" && v.Result("小白停一下", .87f, true, 2600) == VoiceAction.Interrupt, "ignore echo, allow barge-in");
    v.Go(VoiceStage.Quiet, 2800);
    v.Tick(3500, false, false);
    OK(v.stage == VoiceStage.Quiet, "echo guard");
    v.Tick(3600, false, false);
    v.Tick(23602, false, false);
    OK(v.stage == VoiceStage.Waiting && v.Tick(124000, false, false) == VoiceAction.Exit, "standby then timeout");
    OK(LiveFlow.Sensitive("小白，忘记第1条") && LiveFlow.Sensitive("请记住明天有考试") && !LiveFlow.Sensitive("我明天有考试"), "memory guard");
    var meta = ChatWindow.Recognizer();
    OK(meta != null, "zh-CN recognizer");
    using (var engine = new SpeechRecognitionEngine(meta))
    {
      var wake = ChatWindow.SpeechChoices(meta, "wake", LiveFlow.starts);
      var stop = ChatWindow.SpeechChoices(meta, "control", LiveFlow.controls);
      engine.LoadGrammar(wake);
      engine.LoadGrammar(stop);
      var a = engine.EmulateRecognize("小白");
      var b = engine.EmulateRecognize("小白停一下");
      var c = engine.EmulateRecognize("结束语聊");
      OK(a != null && a.Grammar == wake && b != null && b.Grammar == stop && c != null && c.Grammar == stop, "native grammar for wake, interrupt and exit");
    }
  }

  static void Until(Func<bool> yes, int budget, string label)
  {
    var watch = Stopwatch.StartNew();
    while (!yes() && watch.ElapsedMilliseconds < budget)
      Pump(40);
    OK(yes(), label);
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
    int casts = 0;
    var d = new Dialogue(life, new Memories(scratch), new LocalBrain(root), delegate (Spell spell)
    {
      if (spell == Spell.Trial)
        casts++;
      return true;
    });
    using (var skin = new Skin())
    using (var w = new ChatWindow(d, skin, 1.5f, new Rectangle(1200, 350, 189, 210)))
    {
      Flow();
      int connected = 0, received = 0;
      ((VoiceLink)Read(w, "speaker")).Dispose();
      var speaker = new VoiceLink(root, wav =>
      {
        Interlocked.Increment(ref received);
        Thread.Sleep(230);
      });
      Set(w, "speaker", speaker);
      speaker.pulse = w.actor.Cue;
      using (var silent = new Silence())
      {
        w.attachAudio = engine =>
        {
          connected++;
          engine.SetInputToAudioStream(silent, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        };
        w.Show();
        w.Activate();
        Pump(125);
        var input = (ChatEntry)Read(w, "input");
        var feed = (MessageFeed)Read(w, "messages");
        var live = (LiveFlow)Read(w, "live");
        var liveButton = (Button)Read(w, "liveButton");
        var mic = (Button)Read(w, "mic");
        var hint = (Label)Read(w, "hint");
        input.Text = "测试草稿";
        input.Select(1, 2);
        Func<bool> draft = () => input.Text == "测试草稿" && input.SelectionStart == 1 && input.SelectionLength == 2;
        OK(connected == 0 && !live.Active, "no automatic recording");
        Click(liveButton);
        var m = Menu();
        OK(m != null && connected == 0, "choose mode before listening");
        Choose(m, 0);
        Pump(350);
        OK(live.Active && connected == 1 && (bool)Read(w, "liveMayLink") == false && live.stage == VoiceStage.Waiting, "active and local-only " + hint.Text);
        Call(w, "LiveResult", "小白", .94f, true);
        Until(() => (int)Read(w, "currentGrammar") == 1, 3600, "dictation enabled");
        Pump(120);
        OK(live.stage == VoiceStage.Listening && w.actor.At(Companion.time.ElapsedMilliseconds).hearing && mic.Text == "取消这句", "visible listening and pose");
        Call(w, "LiveResult", "记住我喜欢橘子", .91f, false);
        Pump(1500);
        OK(live.stage == VoiceStage.Waiting && d.memory.notes.Count == 0 && draft(), "prevent automatic storage");
        Click(mic);
        Until(() => (int)Read(w, "currentGrammar") == 1, 3600, "wake with button");
        int before = feed.Count;
        Call(w, "LiveResult", "你好", .91f, false);
        Pump(460);
        OK(feed.Count == before && draft(), "wait for silence");
        Until(() => received > 0, 20000, "local TTS captured in muted sink");
        OK(feed.Count == before + 2 && draft() && input.Focused && live.stage == VoiceStage.Reading, "auto response, draft and focus");
        Call(w, "LiveResult", "误识别的话", .97f, false);
        Call(w, "LiveResult", "小白停一下", .97f, true);
        OK(!speaker.Playing && live.stage == VoiceStage.Quiet && live.words == "", "interrupt");
        Until(() => live.stage == VoiceStage.Listening && (int)Read(w, "currentGrammar") == 1, 4000, "hands-free followup");
        Call(w, "LiveResult", "这句不要发", .8f, false);
        Click(mic);
        Pump(1400);
        OK(feed.Count == before + 2 && live.stage == VoiceStage.Waiting, "cancel without sending");
        Call(w, "LiveResult", "结束语聊", .91f, true);
        Pump();
        OK(!live.Active && Read(w, "liveEngine") == null && mic.Text == "按住说话" && draft(), "voice exit");
        Call(w, "StartLive", false);
        Pump(230);
        OK(live.Active, "restart");
        w.WindowState = FormWindowState.Minimized;
        Pump(160);
        OK(Read(w, "liveEngine") == null && !live.Active, "minimize closes microphone");
        w.WindowState = FormWindowState.Normal;
        Pump();
        OK(!live.Active && draft(), "restore without recording or draft damage");
        silent.Finish();
        w.Close();
        Pump();
      }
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
