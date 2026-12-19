using System;
using System.IO;
using System.Threading;

// Exercise the same decisions as a clean installation, without requesting a
// real Codex session, opening an audio device, or depending on a local model.
internal static class OfflineCheck
{
  private static int count;
  static void Check(bool ok, string message)
  {
    if (!ok)
      throw new Exception(message);
    Console.WriteLine(message + " PASS");
    count++;
  }

  [STAThread]
  static int Main(string[] args)
  {
    try
    {
      string scratch = Path.Combine(args[0], "offline-" + Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(scratch);
      var profile = new Profile(scratch);
      var character = new Character(profile, new MagicBook(null), 0);
      var brain = new LocalBrain(scratch);
      var talk = new Dialogue(character, new Memories(scratch), brain, null);
      var route = new ChatRoute(talk);
      Check(!brain.Available, "no model installed");
      using (var voice = new VoiceLink(scratch))
        Check(!voice.Available, "no voice installed");
      Check(!HearingLink.Present(HearingLink.Folder(scratch)), "no ASR installed");
      Check(route.select == ChatPath.Automatic, "default route");
      route.host = null;
      var q = route.Prepare("今天怎么样");
      Check(q.host == null && !q.local && q.cloudPrompt == null, "offline prompt uses no endpoint");
      var answer = route.Generate(q, CancellationToken.None, null, null);
      Check(answer.kind == AnswerKind.Simple && !String.IsNullOrWhiteSpace(answer.text), "fallback gives a visible reply");
      route.host = new OnlineHost("unreachable-test-double", () => true);
      var draft = route.Prepare("离线草稿", false);
      Check(draft.host == null && draft.cloudPrompt == null, "offline draft stays local");
      route.Change(ChatPath.Local);
      Check(new ChatRoute(talk).select == ChatPath.Local, "local preference survives restart");
      route.Change(ChatPath.Simple);
      Check(!route.CanRun, "simple mode needs no engine");
      var flow = new LiveFlow();
      flow.Start(1);
      foreach (var phrase in new[] { "结束语聊", "结术语聊", "小白，结术语聊。", "结束与聊", "退出语聊" })
      {
        string key = LiveFlow.CommandKey(phrase);
        Check(Array.IndexOf(LiveFlow.controls, key) >= 0, "local recognizer classifies exit before dictation");
        Check(flow.Result(key, 1, true, 10) == VoiceAction.Exit, "exit is accepted in wake mode");
        flow.Go(VoiceStage.Reading, 20);
        Check(flow.Result(phrase, 1, true, 30) == VoiceAction.Exit, "exit while reading");
        flow.Go(VoiceStage.Listening, 40);
        Check(flow.Result(phrase, 1, false, 50) == VoiceAction.Exit && flow.words == "", "exit never sent as a question");
        flow.Go(VoiceStage.Waiting, 60);
      }
      flow.Go(VoiceStage.Listening, 70);
      foreach (var phrase in new[] { "不要结束语聊", "结术语聊是什么", "小白结束语聊了吗" })
      {
        Check(Array.IndexOf(LiveFlow.controls, LiveFlow.CommandKey(phrase)) < 0, "ordinary speech is not a command");
        Check(flow.Result(phrase, 1, false, 80) == VoiceAction.None && flow.words.Contains(phrase), "preserve ordinary dictation");
      }
      Console.WriteLine("PASS " + count);
      return 0;
    }
    catch (Exception e)
    {
      Console.Error.WriteLine(e);
      return 1;
    }
  }
}
