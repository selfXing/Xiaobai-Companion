using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

// Real edit controls on a separate, noninteractive window desktop. No global
// keystrokes, default-desktop interaction, audio, Codex messages or user settings.
class FocusCheck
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

  static void Exercise(string dir, string root)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string scratch = Path.Combine(dir, "Focus-" + Guid.NewGuid().ToString("N"));
    var profile = new Profile(scratch);
    profile.Set("route", 1);
    profile.Flush(true);
    var life = new Character(profile, new MagicBook(null), 0);
    var d = new Dialogue(life, new Memories(scratch), new LocalBrain(root), null);
    using (var skin = new Skin())
    using (var w = new ChatWindow(d, skin, 1.25f, new Rectangle(1200, 350, 189, 210)))
    using (var other = new Form
    {
      Text = "Other",
      ShowInTaskbar = false,
      StartPosition = FormStartPosition.Manual,
      Bounds = new Rectangle(0, 0, 260, 180)
    }

    )
    {
      var outsider = new TextBox();
      other.Controls.Add(outsider);
      w.ShowInTaskbar = false;
      w.Show();
      w.Activate();
      Pump(160);
      var input = (ChatEntry)Read(w, "input");
      var send = (Button)Read(w, "send");
      var read = (CheckBox)Read(w, "read");
      var feed = (MessageFeed)Read(w, "messages");
      Console.WriteLine("window=" + w.Handle + " input=" + input.Handle + " fg=" + GetForegroundWindow() + " active=" + GetActiveWindow() + " focus=" + GetFocus());
      OK(w.ActiveControl == input && input.Focused, "active composer on open");
      input.Text = "小白陪我";
      input.Select(1, 2);
      Click(feed);
      OK(input.Focused && input.SelectionStart == 1 && input.SelectionLength == 2, "click feed keeps selection");
      bool hasSpeaker = ((VoiceLink)Read(w, "speaker")).Available;
      bool hasModel = d.model.Available;
      Click(read);
      OK(read.Checked == hasSpeaker && input.Focused && input.SelectionStart == 1 && input.SelectionLength == 2, "click read option retains caret");
      read.Checked = false;
      input.Text = "今天想在花园里逛逛，有什么建议吗？";
      Click(send, 105);
      Console.WriteLine("busy=" + Read(w, "busy") + " focus=" + GetFocus() + " fg=" + GetForegroundWindow());
      OK(input.Focused && (bool)Read(w, "busy") == hasModel && input.Enabled && input.TextLength == 0, "send returns focus");
      if (!hasModel)
        OK(!String.IsNullOrWhiteSpace(feed.Last), "simple mode responds synchronously");
      input.Text = "这是下一句草稿";
      input.Select(3, 1);
      SendMessage(input.Handle, 0x10D, IntPtr.Zero, IntPtr.Zero);
      OK(input.Choosing, "Chinese composition active");
      WaitReply(w);
      OK(input.Composing && input.Focused && input.Text == "这是下一句草稿" && input.SelectionStart == 3 && input.SelectionLength == 1, "reply during IME preserves edit");
      Call(w, "Submit");
      OK(input.Text == "这是下一句草稿" && !(bool)Read(w, "busy"), "never submit composition");
      SendMessage(input.Handle, 0x10E, IntPtr.Zero, IntPtr.Zero);
      OK(!input.Composing && input.Choosing, "IME commit cooldown");
      Pump(135);
      OK(!input.Choosing, "IME normal after commit");
      var pop = new ContextMenuStrip();
      pop.Items.Add("测试");
      Call(w, "MenuPopup", pop, (Button)Read(w, "modeSwitch"));
      Pump();
      OK((bool)Read(w, "choosingMenu") && pop.Visible, "menu interactive");
      pop.Close();
      Pump(120);
      OK(input.Focused && input.Text == "这是下一句草稿" && input.SelectionStart == 3, "back from menu");
      Set(w, "keyboardNav", true);
      send.Focus();
      Pump();
      OK(send.Focused, "intentional keyboard navigation respected");
      Call(w, "AfterClick");
      Pump();
      OK(input.Focused, "after button");
      input.Text = "给我一句鼓励吧。";
      Call(w, "Submit");
      input.Text = "还在编辑";
      input.Select(2, 0);
      other.Show();
      other.Activate();
      outsider.Focus();
      Pump(60);
      OK(outsider.Focused, "other editor activated");
      Call(w, "AfterClick");
      Call(w, "CheckLink");
      WaitReply(w);
      OK(outsider.Focused && GetActiveWindow() == other.Handle && input.Text == "还在编辑", "reply cannot take focus from other window");
      w.Activate();
      Pump(100);
      OK(input.Focused && input.SelectionStart == 2, "restore focus on return");
      input.Text = "写十二句简单的童话";
      Click(send);
      input.Text = "下一句哦";
      input.Select(2, 1);
      if ((bool)Read(w, "busy"))
        Click(send);
      WaitReply(w);
      OK(input.Focused && input.Text == "下一句哦" && input.SelectionStart == 2 && input.SelectionLength == 1, "stop keeps caret");
      for (int i = 0; i < 24; i++)
      {
        input.Text = "正在输入" + i;
        input.Select(1, 2);
        if (i % 3 == 0)
          Call(w, "AfterClick");
        Click(read, new[] { 0, 16, 39, 73, 127, 240 }[i % 6]);
        if (read.Checked != hasSpeaker)
          throw new Exception("unexpected speech availability " + i);
        read.Checked = false;
        if (!input.Focused || input.SelectionStart != 1 || input.SelectionLength != 2)
          throw new Exception("repeat " + i);
      }

      OK(true, "24 timed controls and overlapping callbacks");
      w.Close();
      other.Close();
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
