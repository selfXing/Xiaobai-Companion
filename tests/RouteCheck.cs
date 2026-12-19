using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

class RouteCheck
{
  static int n;
  static void OK(bool success, string test)
  {
    if (!success)
      throw new Exception(test);
    Console.WriteLine(test + " PASS");
    n++;
  }

  static object Read(object o, string name)
  {
    return o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
  }

  static object Call(object o, string name, params object[] args)
  {
    return o.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(o, args);
  }

  static void Spin(ChatWindow w)
  {
    var sw = Stopwatch.StartNew();
    while ((bool)Read(w, "busy") && sw.ElapsedMilliseconds < 82000)
    {
      Application.DoEvents();
      Thread.Sleep(22);
    }

    Application.DoEvents();
    OK(!(bool)Read(w, "busy"), "UI session completed");
  }

  static void Photo(ChatWindow w, string file)
  {
    var create = typeof(Control).GetMethod("CreateControl", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);
    create.Invoke(w, new object[] { true });
    foreach (Control c in w.Controls)
    {
      var h = c.Handle;
      c.PerformLayout();
      c.Update();
    }

    w.PerformLayout();
    Application.DoEvents();
    using (var b = new Bitmap(w.Width, w.Height))
    {
      w.DrawToBitmap(b, new Rectangle(0, 0, w.Width, w.Height));
      b.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }
  }

  [STAThread]
  static int Main(string[] args)
  {
    Companion.SetProcessDpiAwarenessContext((IntPtr)(-4));
    Control.CheckForIllegalCrossThreadCalls = true;
    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    string dir = args[0], scratch = Path.Combine(dir, "Route-" + Guid.NewGuid().ToString("N"));
    bool authorized = args.Length > 2 && args[2] == "--live";
    try
    {
      var p = new Profile(scratch);
      var life = new Character(p, new MagicBook(null), 0);
      var model = new LocalBrain(args[1]);
      var d = new Dialogue(life, new Memories(scratch), model, null);
      var route = new ChatRoute(d);
      OK(route.select == ChatPath.Automatic, "fresh automatic");
      var old = new Profile(scratch);
      old.Set("local", false);
      var oldChat = new Dialogue(new Character(old, new MagicBook(null), 0), d.memory, model, null);
      OK(new ChatRoute(oldChat).select == ChatPath.Simple, "respect legacy AI opt-out");
      var host = OnlineHost.Current();
      OK(model.Available, "local model ready");
      route.host = new OnlineHost("never-run", () => true);
      d.Local("记住最爱在松林里散步");
      d.Include("本机草稿", "离线答复");
      var req = route.Prepare("松林附近有些什么呢？");
      OK(req.prompt.Contains("松林里散步") && req.prompt.Contains("本机草稿") && !req.cloudPrompt.Contains("松林里散步") && !req.cloudPrompt.Contains("本机草稿"), "no offline data in Codex request");
      OK(route.Prepare("尚未发出的文字", false).host == null, "local drafts protected");
      for (int i = 1; i <= 4; i++)
        route.Accept("在线第" + i, new ChatAnswer { kind = AnswerKind.Codex, model = "test", text = "回信第" + i });
      req = route.Prepare("还有呢");
      OK(!req.cloudPrompt.Contains("第1") && req.cloudPrompt.Contains("在线第2") && req.cloudPrompt.Contains("回信第4") && !req.prompt.Contains("回信第4"), "three online rounds only");
      route.Accept("断开", new ChatAnswer { kind = AnswerKind.Local, dropped = true, text = "本地接答" });
      OK(route.Cooling && !route.Linked && route.Prepare("等下再试").host == null, "short outage stays local");
      route.Change(ChatPath.Automatic);
      OK(!route.Cooling, "manual retry after failure");
      route.Change(ChatPath.Local);
      OK(!route.Linked && route.host == null && new ChatRoute(d).select == ChatPath.Local && route.Prepare("本机").cloudPrompt == null, "saved offline mode");
      route.Change(ChatPath.Simple);
      OK(route.Generate(route.Prepare("不调用"), CancellationToken.None, null, null).kind == AnswerKind.Simple, "simple mode");
      route.Change(ChatPath.Automatic);
      route.host = new OnlineHost("never-run", () => false);
      OK(!route.Linked && route.Prepare("关闭").host == null, "desktop gone");
      d.recent.Clear();
      using (var cts = new CancellationTokenSource())
      {
        cts.Cancel();
        bool canceled = false;
        try
        {
          route.Generate(route.Prepare("打断"), cts.Token, null, null);
        }
        catch (OperationCanceledException)
        {
          canceled = true;
        }

        OK(canceled, "cancellation never downgrades");
      }

      d.memory.Erase(-1);
      if (authorized)
      {
        OK(host != null && host.open(), "signed-in app surface");
        bool alive = true, stage = false, switched = false;
        route.host = new OnlineHost(host.program, () => alive);
        req = route.Prepare("说一句简短的早安吧。");
        var watch = Stopwatch.StartNew();
        var result = route.Generate(req, CancellationToken.None, m =>
        {
          Console.WriteLine("before simulated close " + m);
          stage = true;
          alive = false;
        }, () => switched = true);
        Console.WriteLine("simulated close " + watch.ElapsedMilliseconds + "ms " + result.text);
        OK(result.kind == AnswerKind.Local && !String.IsNullOrWhiteSpace(result.text) && stage && result.dropped && switched, "closed during connection -> real local model");
        route.RefreshHost();
        OK(route.Linked, "automatic reconnect");
      }

      using (var skin = new Skin())
      using (var w = new ChatWindow(d, skin, 1.5f, new Rectangle(1200, 550, 198, 214)))
      {
        var h = w.Handle;
        var r = (ChatRoute)Read(w, "route");
        var input = (ChatEntry)Read(w, "input");
        var sub = (Label)Read(w, "sub");
        var feed = (MessageFeed)Read(w, "messages");
        Photo(w, Path.Combine(dir, "auto-initial.png"));
        if (authorized)
        {
          OK(r.Linked, "UI auto");
          input.Text = "小白，今天给我看个什么小魔法呀？用一句话描述给我听就好。";
          var watch = Stopwatch.StartNew();
          Call(w, "Submit");
          OK((bool)Read(w, "busy"), "online busy");
          input.Text = "我想继续问的草稿";
          input.Select(2, 2);
          Spin(w);
          Console.WriteLine("online " + sub.Text + " " + watch.ElapsedMilliseconds + "ms " + feed.Last);
          OK(!String.IsNullOrWhiteSpace(r.lastModel) && sub.Text.Contains(r.lastModel) && feed.Count == 3, "Codex UI real reply");
          OK(input.Text == "我想继续问的草稿" && input.SelectionStart == 2 && input.SelectionLength == 2, "selection while Codex replies");
          input.Clear();
          Photo(w, Path.Combine(dir, "auto-talk.png"));
        }

        r.host = null;
        input.Text = "请说一句有趣的问候。";
        OK((bool)Read(w, "localDraft"), "draft created offline");
        r.RefreshHost();
        if (authorized)
          OK(r.Linked && !(bool)w.GetType().GetProperty("UseOnline", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w, null), "reopen protects offline draft");
        Call(w, "Submit");
        input.Text = "小龙写了一个新的故事";
        input.Select(3, 1);
        Spin(w);
        OK(((string)Read(w, "lastOrigin")).Contains("Qwen") && input.SelectionStart == 3 && input.SelectionLength == 1 && input.Text == "小龙写了一个新的故事", "offline draft sent only to Qwen and caret retained");
        input.Clear();
        r.Change(ChatPath.Local);
        input.Text = "请慢慢写一段童话故事";
        Call(w, "Submit");
        ((CancellationTokenSource)Read(w, "pending")).Cancel();
        input.Text = "我还要继续打字";
        input.SelectionStart = 4;
        Spin(w);
        OK(feed.Last.Contains("停在这里") && input.SelectionStart == 4 && input.Text == "我还要继续打字", "stop retains draft");
      }

      Console.WriteLine("ALL " + n);
      return 0;
    }
    catch (Exception ex)
    {
      Console.WriteLine(ex);
      return 1;
    }
  }
}
