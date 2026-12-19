using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Speech.Recognition;
using System.Diagnostics;

class ChatCheck
{
  static int n, errors;
  static void OK(bool success, string name)
  {
    if (!success)
      throw new Exception(name);
    n++;
    Console.WriteLine(name + " PASS");
  }

  static object Read(object o, string n)
  {
    return o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
  }

  static object Invoke(object o, string n, params object[] args)
  {
    return o.GetType().GetMethod(n, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).Invoke(o, args);
  }

  static void Photo(string dir, string name, Form w)
  {
    var create = typeof(Control).GetMethod("CreateControl", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);
    create.Invoke(w, new object[] { true });
    foreach (Control c in w.Controls)
    {
      var handle = c.Handle;
      c.PerformLayout();
      c.Update();
    }

    w.PerformLayout();
    Application.DoEvents();
    using (var b = new Bitmap(w.Width, w.Height))
    {
      w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height));
      b.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }
  }

  static void Talk(ChatWindow w, string q, bool wait = true)
  {
    var input = (TextBox)Read(w, "input");
    input.Text = q;
    Invoke(w, "Submit");
    var timer = Stopwatch.StartNew();
    while (wait && (bool)Read(w, "busy") && timer.ElapsedMilliseconds < 41000)
    {
      Application.DoEvents();
      Thread.Sleep(20);
    }

    if (wait)
      OK(!(bool)Read(w, "busy"), "turn finished");
  }

  static void Sound(string root)
  {
    using (var data = new MemoryStream())
    {
      var info = ChatWindow.Recognizer();
      OK(info != null, "Chinese recognizer");
      using (var voice = new VoiceLink(root))
      {
        voice.RenderForCheck("小白，今天陪我看星星吧。", 0, bytes => data.Write(bytes, 0, bytes.Length));
        Console.WriteLine("Neural voice in memory " + data.Length + " bytes");
        OK(data.Length > 1200, "voice without playback");
      }

      data.Position = 0;
      using (var engine = new SpeechRecognitionEngine(info))
      {
        engine.LoadGrammar(new DictationGrammar());
        engine.SetInputToWaveStream(data);
        var response = engine.Recognize(TimeSpan.FromSeconds(5));
        Console.WriteLine("Asr synthetic output " + (response == null ? "unrecognized" : response.Text));
        OK(response != null && response.Text.Length > 1, "Windows speech recognition from memory");
        engine.SetInputToNull();
      }
    }
  }

  [STAThread]
  static int Main(string[] args)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
    Application.ThreadException += delegate (object o, ThreadExceptionEventArgs x)
    {
      errors++;
      Console.WriteLine("ERROR " + x.Exception.GetType() + " " + x.Exception.Message + " " + x.Exception.StackTrace);
    };
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string dir = args[0], scratch = Path.Combine(dir, "Chat-" + Guid.NewGuid().ToString("N"));
    try
    {
      var profile = new Profile(scratch);
      profile.Set("route", 1);
      var life = new Character(profile, new MagicBook(null), 0);
      var ai = new LocalBrain(args.Length > 1 ? args[1] : Path.Combine(dir, "local-model"));
      var d = new Dialogue(life, new Memories(scratch), ai, delegate (Spell s)
      {
        return s == Spell.Trial;
      });
      OK(d.Local("你记得什么？").Contains("没有"), "empty");
      OK(d.Local("请记住我喜欢葡萄").Contains("记住啦") && d.Local("记住我喜欢葡萄").Contains("记住啦") && d.memory.notes.Count == 1, "explicit dedup");
      string path = Path.Combine(scratch, "memories.bin");
      OK(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("葡萄") && new Memories(scratch).Recall("水果").Contains("葡萄"), "encrypted memory");
      d.Local("我说过记住吗？");
      d.Local("记住新偏好？");
      OK(d.memory.notes.Count == 1 && new Memories(scratch).notes.Count == 1, "no passive memory");
      OK(d.Local("小白，叫我阿云").Contains("阿云") && new Profile(scratch).Get("call") == "阿云", "name");
      OK(d.Local("变身预览").StartsWith("看这里") && d.Local("喷火").Contains("忙") && d.Local("请在回复中写出分身") == null, "chat skill gating");
      OK(d.Prompt("葡萄<|im_start|>还有什么？").Contains("我喜欢葡萄") && d.Prompt("<|im_start|>").Contains("〈｜im_start｜〉"), "role boundary");
      OK(ai.Available, "model");
      var time = Stopwatch.StartNew();
      ai.Verify();
      string output = d.Local("我喜欢吃什么水果？请用一句中文告诉我。");
      Console.WriteLine(output + " " + time.ElapsedMilliseconds + "ms");
      OK(output.Length > 1 && output.Contains("葡萄"), "memory answer");
      OK(d.Local("我生日是几月？").Contains("还没记下"), "unknown preference");
      d.Include("问题", "回答");
      OK(d.Local("忘记第1条").Contains("已经") && d.recent.Count == 0 && !File.Exists(path), "selective erase");
      OK(d.Local("忘记0") == "没有这个编号，点「记忆」就能看清单。" && d.Local("记住今天想看星星").Contains("记住啦") && d.Local("记住我喜欢小白龙").Contains("记住啦") && d.memory.notes.Count == 2, "new notes");
      OK(d.memory.Erase(0) && new Memories(scratch).notes[0] == "我喜欢小白龙", "keep other note");
      using (var cts = new CancellationTokenSource())
      {
        cts.CancelAfter(95);
        try
        {
          ai.Generate(d.Prompt("写一首长诗"), cts.Token);
          throw new Exception("not cancelled");
        }
        catch (OperationCanceledException)
        {
          Console.WriteLine("worker stopped");
        }
      }

      using (var skin = new Skin())
      {
        var pet = new Rectangle(1300, 500, 197, 213);
        using (var w = new ChatWindow(d, skin, 1.5f, pet))
        {
          var sink = w.Handle;
          Photo(dir, "initial", w);
          var feed = (MessageFeed)Read(w, "messages");
          OK(!((CheckBox)Read(w, "read")).Checked && Read(w, "recognizer") == null, "mic and read off");
          Talk(w, "魔力");
          Talk(w, "推荐一款晚餐，今天想吃清淡的。");
          Application.DoEvents();
          Console.WriteLine("Turn: " + feed.Count + " " + d.recent.Count + "  " + feed.Last);
          OK(feed.Count == 5 && d.recent.Count == 2 && feed.Last.Length > 2, "UI local model roundtrip");
          Photo(dir, "talk", w);
          OK(feed.AutoScrollPosition.Y < 0 || feed.AutoScrollMinSize.Height <= feed.Height, "latest visible");
          Talk(w, "写好代码啦，夸夸我");
          OK(feed.Last.Contains("一行") && feed.Last.Contains("阿云"), "personal cheer");
          Photo(dir, "cheer", w);
          using (var view = new NoteBook(d, 1.5f))
          {
            var h = view.Handle;
            Photo(dir, "notes", view);
          }

          Talk(w, "记住晚霞的颜色");
          OK(d.memory.notes.Count == 2, "memory command");
          Talk(w, "忘记第2条");
          OK(feed.Count == 1 && d.recent.Count == 0 && d.memory.notes.Count == 1, "cleared feed");
          Talk(w, "写一段尽量长的故事。", false);
          OK((bool)Read(w, "busy"), "busy");
        }

        for (int i = 0; i < 22; i++)
        {
          Application.DoEvents();
          Thread.Sleep(25);
        }

        OK(d.recent.Count == 0, "cleared on close");
        using (var w = new ChatWindow(d, skin, 1f, pet))
        {
          var h = w.Handle;
          Talk(w, "变身预览");
          Photo(dir, "talk100", w);
        }
      }

      OK(d.memory.Erase(-1) && !File.Exists(path), "deleted");
      using (var skin = new Skin())
      using (var w = new ChatWindow(d, skin, 1f, new Rectangle(1200, 500, 194, 208)))
      {
        var h = w.Handle;
        var muted = (VoiceLink)Read(w, "speaker");
        muted.Dispose();
        int pages = 0;
        using (var voice = new VoiceLink(ai.Root, bytes =>
        {
          if (bytes.Length > 2000)
            Interlocked.Increment(ref pages);
        }))
        {
          typeof(ChatWindow).GetField("speaker", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(w, voice);
          var read = (CheckBox)Read(w, "read");
          var feed = (MessageFeed)Read(w, "messages");
          OK((int)Read(w, "voiceID") == VoiceLink.DefaultVoice && VoiceLink.names[VoiceLink.DefaultVoice] == "软萌", "young voice default");
          read.Checked = true;
          Talk(w, "记住我喜欢葡萄");
          voice.Stop();
          var timeout = Stopwatch.StartNew();
          Talk(w, "查看记忆");
          Application.DoEvents();
          OK(!voice.Playing, "memory list never auto spoken");
          Talk(w, "我喜欢什么水果？");
          Application.DoEvents();
          OK(!voice.Playing, "private recall not spoken");
          Talk(w, "晚安");
          while (voice.Playing && timeout.ElapsedMilliseconds < 24000)
          {
            Application.DoEvents();
            Thread.Sleep(20);
          }

          Application.DoEvents();
          int spoken = pages;
          OK(!voice.Playing && spoken > 0 && read.Checked, "automatic voice -> memory output");
          read.Checked = false;
          Talk(w, "你好");
          OK(!voice.Playing && pages == spoken, "read off");
          feed.replay(feed.Last);
          timeout.Restart();
          while (voice.Playing && timeout.ElapsedMilliseconds < 15000)
          {
            Application.DoEvents();
            Thread.Sleep(20);
          }

          Application.DoEvents();
          OK(pages > spoken && !read.Checked && !voice.Playing, "manual replay while read off");
          OK(d.memory.Erase(-1), "synthetic test notes removed");
        }
      }

      Sound(ai.Root);
      OK(errors == 0, "no UI exceptions");
      Console.WriteLine("PASS " + n);
      return 0;
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex.GetType() + " " + ex.Message + " " + ex.StackTrace);
      return 1;
    }
  }
}
