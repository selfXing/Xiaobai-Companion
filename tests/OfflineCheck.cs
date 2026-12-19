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
