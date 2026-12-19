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
class AcousticCheck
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

  static string folder;
  static void Await(Func<bool> f, string label, int limit = 6000)
  {
    Stopwatch watch = Stopwatch.StartNew();
    while (!f() && watch.ElapsedMilliseconds < limit)
      Pump(29);
    OK(f(), label + " (" + watch.ElapsedMilliseconds + " ms)");
  }

  static byte[] Audio(VoiceLink tool, string words, int sid = 2)
  {
    using (var mem = new MemoryStream())
    {
      mem.Write(new byte[15400], 0, 15400);
      tool.RenderForCheck(words, sid, data => mem.Write(data, 44, data.Length - 44));
      mem.Write(new byte[41472], 0, 41472);
      var source = mem.ToArray();
      var pcm = new byte[(int)Math.Ceiling((source.Length / 3) * 2 / 1024d) * 1024];
      for (int i = 0; i + 5 < source.Length; i += 6)
      {
        int pos = i / 3 * 2;
        pcm[pos] = source[i];
        pcm[pos + 1] = source[i + 1];
        pcm[pos + 2] = source[i + 4];
        pcm[pos + 3] = source[i + 5];
      }

      return pcm;
    }
  }

  static void StreamTo(HearingLink ear, byte[] pcm)
  {
    byte[] buf = new byte[1024];
    for (int i = 0; i < pcm.Length; i += 1024)
    {
      if (ear.ended)
        return;
      Buffer.BlockCopy(pcm, i, buf, 0, 1024);
      ear.BlockForTest(buf);
    }
  }

  static void Exercise(string dir, string root)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Application.EnableVisualStyles();
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    Application.SetCompatibleTextRenderingDefault(false);
    string scratch = Path.Combine(dir, "Acoustic-" + Guid.NewGuid().ToString("N"));
    var profile = new Profile(scratch);
    profile.Set("route", 2);
    profile.Flush(true);
    var life = new Character(profile, new MagicBook(null), 0);
    var d = new Dialogue(life, new Memories(scratch), new LocalBrain(root), null);
    using (var skin = new Skin())
    using (var w = new ChatWindow(d, skin, 1.25f, new Rectangle(800, 330, 184, 210)))
    {
      int chunks = 0;
      byte[] echo = null;
      ((VoiceLink)Read(w, "speaker")).Dispose();
      using (var hold = new ManualResetEvent(false))
      using (var voice = new VoiceLink(root, b =>
      {
        var pcm = new byte[(int)Math.Ceiling((((b.Length - 44) / 3) * 2 + 40200) / 1024d) * 1024];
        for (int i = 44; i + 5 < b.Length; i += 6)
        {
          int pos = 8000 + (i - 44) / 3 * 2;
          pcm[pos] = b[i];
          pcm[pos + 1] = b[i + 1];
          pcm[pos + 2] = b[i + 4];
          pcm[pos + 3] = b[i + 5];
        }

        echo = pcm;
        Interlocked.Increment(ref chunks);
        hold.WaitOne(9500);
      }))
      {
        Set(w, "speaker", voice);
        voice.pulse = w.actor.Cue;
        byte[] wake = Audio(voice, "小白。"), q = Audio(voice, "我明天有面试。"), stop = Audio(voice, "小白停一下。"), other = Audio(voice, "今天天气真好。"), leave = Audio(voice, "结束语聊。");
        w.Show();
        w.Activate();
        Pump(130);
        var feed = (MessageFeed)Read(w, "messages");
        var live = (LiveFlow)Read(w, "live");
        var input = (TextBox)Read(w, "input");
        var hint = (Label)Read(w, "hint");
        input.Text = "本地草稿";
        input.Select(1, 2);
        string home = folder ?? HearingLink.Folder(root);
        if (!HearingLink.Present(home))
          throw new Exception("missing hearing components");
        Call(w, "StartEar", home, false, true);
        var ear = (HearingLink)Read(w, "ear");
        var original = ear.report;
        ear.report = (kind, ver, s) =>
        {
          Console.WriteLine(kind + " " + ver + " " + s);
          original(kind, ver, s);
        };
        Func<int> mode = () => (int)Read(w, "currentGrammar");
        Await(() => mode() == 0, "local model ready", 16000);
        StreamTo(ear, other);
        Pump(600);
        OK(live.stage == VoiceStage.Waiting && feed.Count == 1, "ignore background before wake");
        StreamTo(ear, wake);
        Await(() => mode() == 1 && live.stage == VoiceStage.Listening, "wake from synthesized short word");
        using (var b = new Bitmap(w.Width, w.Height))
        {
          w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height));
          b.Save(Path.Combine(dir, "live-chat.png"), System.Drawing.Imaging.ImageFormat.Png);
        }

        StreamTo(ear, q);
        Await(() => live.words.Length > 0, "recognize Chinese speech");
        OK(live.words.Contains("面试"), "transcript");
        Await(() => chunks > 0 && mode() == 2, "pause sends; automatic speech routed to in-memory sink", 12000);
        OK(feed.Count == 3 && input.Focused && input.Text == "本地草稿" && input.SelectionStart == 1 && input.SelectionLength == 2 && d.memory.notes.Count == 0, "one answer, edit and privacy preserved");
        StreamTo(ear, echo);
        Pump(620);
        OK(live.words == "" && feed.Count == 3 && live.stage == VoiceStage.Reading, "ignore TTS echo");
        StreamTo(ear, stop);
        Await(() => !voice.Playing, "voice interruption");
        hold.Set();
        Await(() => mode() == 1 && live.stage == VoiceStage.Listening, "listens again without wake");
        StreamTo(ear, leave);
        Await(() => !live.Active && Read(w, "ear") == null, "exit by spoken command");
        Await(() => ear.ended, "worker released");
        OK(hint.Text.Contains("麦克风已关") && feed.Count == 3, "voice commands stay local");
        Call(w, "StartEar", home, false, true);
        var again = (HearingLink)Read(w, "ear");
        w.Close();
        Pump();
        Await(() => again.ended, "closing during startup", 13000);
      }
    }
  }

  static int Main(string[] args)
  {
    if (args.Length >= 3)
      folder = args[2];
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
