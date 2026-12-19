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
class ButtonCheck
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

  static Button ButtonFor(ChatWindow w, string text)
  {
    foreach (Control c in w.Controls)
      if (c is Button && c.Text == text)
        return (Button)c;
    throw new Exception("missing button " + text);
  }

  static void MemoryWindow(ChatWindow w)
  {
    bool opened = false, closed = false;
    using (var tick = new System.Windows.Forms.Timer
    {
      Interval = 90
    }

    )
    {
      tick.Tick += delegate
      {
        NoteBook notebook = null;
        foreach (Form f in Application.OpenForms)
          if (f is NoteBook)
          {
            notebook = (NoteBook)f;
            break;
          }

        if (notebook == null)
          return;
        tick.Stop();
        opened = notebook.Visible && notebook.Owner == w;
        var finish = (Button)Read(notebook, "close");
        SendMessage(finish.Handle, 0x201, (IntPtr)1, (IntPtr)0x00050005);
        Pump(82);
        SendMessage(finish.Handle, 0x202, IntPtr.Zero, (IntPtr)0x00050005);
        closed = notebook.DialogResult == DialogResult.OK;
        if (!closed)
          notebook.Close();
      };
      tick.Start();
      Click((Button)Read(w, "book"), 115);
      tick.Stop();
    }

    OK(opened && closed && w.Enabled && !(bool)Read(w, "insideBook"), "open and close memory dialog");
  }

  sealed class Silence : MemoryStream
  {
    volatile bool finished;
    internal void Finish()
    {
      finished = true;
    }

    internal Silence() : base(new byte[16000 * 2 * 9], false)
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

  static void Mic(ChatWindow w, ChatEntry input, MessageFeed feed)
  {
    int connected = 0;
    int size = feed.Count;
    using (var silent = new Silence())
    {
      w.attachAudio = engine =>
      {
        connected++;
        engine.SetInputToAudioStream(silent, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
      };
      var mic = (Button)Read(w, "mic");
      SendMessage(mic.Handle, 0x201, (IntPtr)1, (IntPtr)0x00050005);
      Pump(340);
      OK(mic.Capture && mic.Focused && connected == 1 && Read(w, "recognizer") != null && mic.Text == "松开结束", "hold with in-memory audio");
      var watch = Stopwatch.StartNew();
      silent.Finish();
      SendMessage(mic.Handle, 0x202, IntPtr.Zero, (IntPtr)0x00050005);
      Pump(62);
      while (Read(w, "recognizer") != null && watch.ElapsedMilliseconds < 4500)
        Pump(30);
      Pump(65);
      Console.WriteLine("release wait " + watch.ElapsedMilliseconds + "ms");
      OK(watch.ElapsedMilliseconds < 4700 && mic.Enabled && mic.Text == "按住说话" && Read(w, "recognizer") == null && input.Focused && size == feed.Count, "release microphone without sending");
    }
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
      int chunks = 0;
      ((VoiceLink)Read(w, "speaker")).Dispose();
      var speaker = new VoiceLink(root, wav =>
      {
        Interlocked.Increment(ref chunks);
      });
      Set(w, "speaker", speaker);
      w.Show();
      w.Activate();
      Pump(120);
      var input = (ChatEntry)Read(w, "input");
      var send = (Button)Read(w, "send");
      var read = (CheckBox)Read(w, "read");
      var feed = (MessageFeed)Read(w, "messages");
      var tone = (Button)Read(w, "tone");
      var mode = (Button)Read(w, "modeSwitch");
      var hint = (Label)Read(w, "hint");
      OK(input.Focused, "initial focus");
      Click(send);
      OK(hint.Text.Contains("输入框") && input.Focused && feed.Count == 1, "empty send feedback");
      const string draft = "写到一半的草稿";
      input.Text = draft;
      input.Select(1, 3);
      Func<bool> intact = () => input.Text == draft && input.Focused && input.SelectionStart == 1 && input.SelectionLength == 3;
      var route = (ChatRoute)Read(w, "route");
      Click(tone, 152);
      var m = Menu();
      OK(m != null && m.Items.Count >= 5 && m.Visible, "voice options show");
      Choose(m, 1);
      OK((int)Read(w, "voiceID") == 0 && new Profile(scratch).Num("voice", 9) == 0 && intact(), "voice change persists and focus returns");
      Click(mode, 65);
      m = Menu();
      OK(m != null && m.Items.Count == 3, "mode options show");
      Choose(m, 2);
      OK(route.select == ChatPath.Simple && new Profile(scratch).Num("route") == 2 && intact(), "select simple");
      Click(mode, 75);
      Choose(Menu(), 1);
      OK(route.select == ChatPath.Local && intact(), "select local");
      MemoryWindow(w);
      Pump(82);
      OK(intact(), "memory preserves draft");
      Click(ButtonFor(w, "陪伴记录"));
      OK(intact() && feed.Count == 3 && feed.Last.Contains("陪你"), "history with draft");
      Click(ButtonFor(w, "变身预览"));
      OK(casts == 1 && feed.Count == 5 && feed.Last.Contains("长裙") && intact(), "preview with draft");
      Click(ButtonFor(w, "玩法"));
      OK(intact() && feed.Count == 7 && feed.Last.Contains("试试"), "help with draft");
      Click(ButtonFor(w, "记住…"));
      OK(input.Text == "记住" + draft && input.Focused && feed.Count == 7, "prepend memory");
      input.Text = "记住我喜欢葡萄";
      Click(send, 125);
      OK(input.Focused && d.memory.notes.Count == 1 && input.TextLength == 0, "save a synthetic memory");
      MemoryWindow(w);
      input.Text = draft;
      input.Select(1, 3);
      Mic(w, input, feed);
      OK(intact(), "audio input preserves draft");
      Click(read, 120);
      OK(read.Checked && intact(), "read on");
      Click(read, 68);
      OK(!read.Checked && intact(), "read off");
      Click(tone, 58);
      Choose(Menu(), 4);
      Pump(85);
      OK(speaker.Playing, "voice preview starts");
      var watch = Stopwatch.StartNew();
      while (chunks == 0 && speaker.Playing && watch.ElapsedMilliseconds < 22000)
        Pump(40);
      OK(chunks > 0, "voice rendered to test sink");
      Click(tone, 61);
      var stop = Menu();
      OK(stop != null && stop.Items.Count == 6 && stop.Items[5].Text.Contains("停止"), "preview stop button");
      Choose(stop, 5);
      OK(!speaker.Playing && intact(), "stop preview");
      input.Text = "你好";
      int prev = feed.Count;
      SendMessage(send.Handle, 0x201, (IntPtr)1, (IntPtr)0x00050005);
      Pump(113);
      SendMessage(send.Handle, 0x200, (IntPtr)1, (IntPtr)0x00A00102);
      Pump(23);
      SendMessage(send.Handle, 0x202, IntPtr.Zero, (IntPtr)0x00A00102);
      Pump();
      OK(feed.Count == prev && input.Text == "你好", "release outside cancels");
      Click(send, 100);
      OK(feed.Count == prev + 2 && input.Focused && input.TextLength == 0, "single subsequent send");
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
