using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

// One input per desktop thread. No messages, arguments or paths are written to disk.
internal enum Mode
{
  None = -1,
  Think,
  Type,
  Shell,
  Read,
  Search,
  Fix,
  Ask,
  Happy,
  Sleep,
  Fail,
  Pat,
  Cake,
  Star
}

// Per-task UI state lives in memory only. The worker publishes a new token
// for each start. Only the UI thread reads or writes the dismissal flag.
internal sealed class SpeechTurn
{
  internal readonly bool started;
  internal bool dismissed, rewarded;
  internal SpeechTurn(bool confirmed = false)
  {
    started = confirmed;
  }
}

internal sealed class Job
{
  internal SpeechTurn turn = new SpeechTurn();
  public string phrase;
  public static string Saying(Mode mode, string input)
  {
    string s = input.Length > 2500 ? input.Substring(0, 2500) : input;
    s = s.ToLowerInvariant();
    if (mode == Mode.Ask || mode == Mode.Fix)
      return null;
    if (Has(s, @"\b(pytest|vitest|unittest|jest|ctest)\b|\b(npm|yarn|pnpm|cargo|dotnet|go) (run )?test\b|\btestplay\.exe\b"))
      return "我来跑一轮测试";
    if (Has(s, @"\bgit (status|log|diff|show)\b"))
      return "我在比对改动";
    if (Has(s, @"\bcsc\.exe|\b(cargo|dotnet|npm|yarn|pnpm) (run )?build\b|\bmsbuild\b"))
      return "我在编译程序";
    if (Has(s, @"image_gen__imagegen|image_generation"))
      return "我在画图呢";
    if (Has(s, @"view_image|open_image"))
      return "我在看图呢";
    if (Has(s, @"compress-archive|make_archive\("))
      return "我在打包文件";
    if (Has(s, @"web__run|web_search|search_query"))
      return "我去查查资料";
    if (Has(s, @"\bget-process\b|\bget-service\b"))
      return "我在检查运行状态";
    if (Has(s, @"apply_patch|edit_file|replace_in_file|str_replace"))
      return "我在改代码";
    if (Has(s, @"get-childitem|list_files|search_files|\.glob\("))
      return "我在找文件";
    if (Has(s, @"select-string|search_code|\b(rg|grep|findstr)\b"))
      return "我在找相关代码";
    return null;
  }

  public Mode state = Mode.None;
  public long last, until;
  public bool running, repair;
  long beganAt;
  int operations;
  public static string Field(string s, string name)
  {
    string key = "\"" + name + "\":\"";
    int i = s.IndexOf(key, StringComparison.Ordinal);
    if (i < 0)
      return "";
    i += key.Length;
    int j = s.IndexOf('"', i);
    return j > i && j - i < 96 ? s.Substring(i, j - i) : "";
  }

  public static Mode Tool(string cmd)
  {
    string s = cmd.ToLowerInvariant();
    if (Has(s, @"request_user_input|requestuserinput|request_approval|ask_user|approval_request"))
      return Mode.Ask;
    if (Has(s, @"image_gen__imagegen|image_generation|apply_patch|write_file|edit_file|replace_in_file|multi_edit|str_replace|create_file|set-content|add-content|writealltext|write_text\(|out-file|write_bytes\(|\btee\s|cat\s*>|\.patch\("))
      return Mode.Type;
    if (Has(s, @"web__run|web_search|search_query|search_files|file_search|search_code|list_files|select-string|\b(grep|rg|findstr|find|ls|dir)\s|get-childitem|\.glob\(|\.rglob\(|\bsearch\b"))
      return Mode.Search;
    if (Has(s, @"read_file|read_resource|view_image|open_file|get-content|readalltext|read_text\(|read_bytes\(|\b(cat|head|tail|less|more|type)\s|\.readfile\(|read_mcp|list_resources"))
      return Mode.Read;
    return Mode.Shell;
  }

  static bool Has(string s, string pat)
  {
    return Regex.IsMatch(s, pat, RegexOptions.CultureInvariant);
  }

  void Begin(Mode m, long now, int hold)
  {
    if (m >= Mode.Type && m <= Mode.Fix)
      operations++;
    state = m;
    last = now;
    until = now + hold;
    running = true;
    phrase = null;
  }

  public Mode At(long now)
  {
    if (!running)
      return now < until ? state : Mode.None;
    if (now - last > 300000)
      return Mode.None;
    if (now < until)
      return state;
    return Mode.Think;
  }

  public void Apply(string category, string type, string data, long now)
  {
    if (category == "event_msg")
    {
      switch (type)
      {
        case "task_started":
          beganAt = now;
          operations = 0;
          turn = new SpeechTurn(true);
          repair = false;
          Begin(Mode.Think, now, 10);
          return;
        case "turn_aborted":
        case "task_aborted":
        case "turn_cancelled":
          running = false;
          state = Mode.None;
          last = until = now;
          repair = false;
          return;
        case "task_complete":
        case "turn_complete":
          if (!running)
            return;
          if (!turn.rewarded)
          {
            turn.rewarded = true;
            Interlocked.Increment(ref Activity.finishes);
            if (turn.started && (now - beganAt >= 90000 || operations >= 10))
              Interlocked.Increment(ref Activity.major);
          }

          running = false;
          last = now;
          state = Mode.Happy;
          until = now + 3500;
          repair = false;
          return;
        case "turn_failed":
        case "task_failed":
          running = false;
          last = now;
          state = Mode.Fail;
          until = now + 4200;
          return;
        case "exec_approval_request":
        case "request_user_input":
        case "apply_patch_approval_request":
          Begin(Mode.Ask, now, 180000);
          return;
        case "item_completed":
          int i = data.IndexOf("\"item\":{", StringComparison.Ordinal);
          if (i < 0)
            return;
          string item = data.Substring(i + 7);
          string k = Field(item, "type");
          if (k == "CommandExecution" || k == "PatchApply" || k == "FileChange")
          {
            if (Field(item, "status") == "failed")
            {
              repair = true;
              Begin(Mode.Fix, now, 2400);
            }
            else if (state != Mode.Fix || now >= until)
            {
              int stop = item.IndexOf(",\"cwd\":", StringComparison.Ordinal);
              string command = stop > 0 ? item.Substring(0, stop) : item;
              Mode m = k == "CommandExecution" ? Tool(command) : Mode.Type;
              if (m == Mode.Shell && state != Mode.None && state != Mode.Think && state != Mode.Ask && now < until)
                m = state;
              Begin(m, now, 1450);
              phrase = Saying(m, command);
              repair = false;
            }
          }
          else if (k == "WebSearch")
            Begin(Mode.Search, now, 1700);
          else if (k == "ImageView")
          {
            Begin(Mode.Read, now, 1500);
            phrase = "我在看图呢";
          }
          else if (k == "Reasoning" || k == "AgentMessage")
          {
            if (!running || now >= until || state == Mode.Ask)
              Begin(Mode.Think, now, 1);
          }

          return;
      }
    }
    else if (category == "response_item")
    {
      if (type == "custom_tool_call" || type == "function_call")
      {
        int off = data.IndexOf("\"name\":\"", StringComparison.Ordinal);
        if (off < 0)
          return;
        string name = Field(data, "name");
        if (name == "wait" || name == "wait_agent")
          return;
        Mode m = Tool(data.Substring(off));
        if (repair && (m == Mode.Type || m == Mode.Shell))
        {
          m = Mode.Fix;
          repair = false;
        }

        Begin(m, now, m == Mode.Ask ? 180000 : 90000);
        phrase = Saying(m, data.Substring(off));
      }
      else if (type == "function_call_output" || type == "custom_tool_call_output")
      {
        if (!running)
          return;
        if (state == Mode.Ask)
          Begin(Mode.Think, now, 1);
        else
        {
          last = now;
          until = Math.Min(until, now + 1550);
        }
      }
    }
  }
}

internal sealed class Trace
{
  public readonly Job job = new Job();
  long pos;
  bool skip;
  int count;
  byte[] prefix = new byte[16384];
  static readonly Encoding utf = new UTF8Encoding(false, false);
  public Trace(long offset)
  {
    pos = offset;
  }

  static string Prefix(FileStream f)
  {
    byte[] b = new byte[4096];
    int n = f.Read(b, 0, b.Length);
    return utf.GetString(b, 0, n);
  }

  public static bool Desktop(FileStream f)
  {
    var s = Prefix(f);
    return s.Contains("\"type\":\"session_meta\"") && s.Contains("\"originator\":\"Codex Desktop\"") && s.Contains("\"thread_source\":\"user\"") && !s.Contains("\"source\":{\"subagent\"");
  }

  void Event(long now)
  {
    int n = Math.Min(count, 220);
    string head = utf.GetString(prefix, 0, n);
    int off = head.IndexOf("\"payload\":{", StringComparison.Ordinal);
    if (off < 0)
      return;
    string cat = Job.Field(head, "type"), type = Job.Field(head.Substring(off + 10), "type");
    string data = "";
    if (type == "custom_tool_call" || type == "function_call" || type == "item_completed")
      data = utf.GetString(prefix, off + 10, count - off - 10);
    job.Apply(cat, type, data, now);
  }

  public void Tail(FileStream f, long now, byte[] buffer)
  {
    long end = f.Length;
    if (pos > end)
    {
      pos = 0;
      count = 0;
      skip = false;
    }

    if (end - pos > 2097152)
    {
      pos = end - 2097152;
      skip = true;
      count = 0;
    }

    f.Position = pos;
    int n;
    while (pos < end && (n = f.Read(buffer, 0, (int)Math.Min(end - pos, buffer.Length))) > 0)
    {
      pos += n;
      for (int j = 0; j < n;)
      {
        int nl = Array.IndexOf(buffer, (byte)10, j, n - j);
        if (!skip)
        {
          int size = Math.Min((nl < 0 ? n : nl) - j, prefix.Length - count);
          if (size > 0)
          {
            Buffer.BlockCopy(buffer, j, prefix, count, size);
            count += size;
          }
        }

        if (nl < 0)
          break;
        if (!skip && count != 0)
        {
          Event(now);
          Array.Clear(prefix, 0, count);
        }

        skip = false;
        count = 0;
        j = nl + 1;
      }
    }
  }
}

internal static class Activity
{
  internal static int finishes, major;
  public static volatile Mode current = Mode.None;
  internal static volatile SpeechTurn speakingTurn;
  public static volatile string phrase;
  public static volatile bool enabled = true;
  public static volatile bool alive;
  static readonly Dictionary<string, long> lengths = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
  static readonly Dictionary<string, Trace> traces = new Dictionary<string, Trace>(StringComparer.OrdinalIgnoreCase);
  static readonly HashSet<string> dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  static readonly byte[] buf = new byte[32768];
  static string root = Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "sessions");
  static void Add(object sender, FileSystemEventArgs e)
  {
    lock (dirty)
    {
      if (dirty.Count < 256)
        dirty.Add(e.FullPath);
    }
  }

  static IEnumerable<string> Today()
  {
    for (int i = 0; i < 2; i++)
    {
      string path = Path.Combine(root, DateTime.Now.AddDays(-i).ToString("yyyy'/'MM'/'dd", System.Globalization.CultureInfo.InvariantCulture));
      if (Directory.Exists(path))
        foreach (var f in Directory.EnumerateFiles(path, "rollout-*.jsonl"))
          yield return f;
    }
  }

  static void Poll(string f, long now, bool initial)
  {
    try
    {
      long len = new FileInfo(f).Length;
      long old;
      bool known = lengths.TryGetValue(f, out old);
      if (initial)
      {
        lengths[f] = len;
        return;
      }

      if (known && len == old)
        return;
      if (!known && len > 262144)
        old = len - 131072;
      if (len == 0)
        return;
      Trace tr;
      if (traces.TryGetValue(f, out tr) && tr == null)
        return;
      using (var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
      {
        if (tr == null)
        {
          if (!Trace.Desktop(stream))
          {
            if (len > 8192)
              traces[f] = null;
            return;
          }

          tr = new Trace(old);
          traces[f] = tr;
        }

        tr.Tail(stream, now, buf);
        lengths[f] = len;
        Array.Clear(buf, 0, buf.Length);
      }
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
  }

  public static Mode Pick(long now)
  {
    long latest = -1;
    Mode chosen = Mode.None;
    string words = null;
    SpeechTurn turn = null;
    foreach (var trace in traces.Values)
    {
      if (trace == null)
        continue;
      Job job = trace.job;
      Mode m = job.At(now);
      if (m == Mode.None)
        continue;
      long pr = job.last + (m == Mode.Ask ? 1000000000L : job.running ? 10000000L : 0);
      if (pr >= latest)
      {
        chosen = m;
        latest = pr;
        turn = job.turn;
      }
    }

    speakingTurn = turn;
    phrase = words;
    return chosen;
  }

  public static void Watch()
  {
    while (!Companion.done)
    {
      current = Mode.None;
      speakingTurn = null;
      alive = false;
      if (!enabled || !Directory.Exists(root))
      {
        Thread.Sleep(400);
        continue;
      }

      try
      {
        lengths.Clear();
        traces.Clear();
        lock (dirty)
          dirty.Clear();
        using (var w = new FileSystemWatcher(root, "rollout-*.jsonl"))
        {
          w.IncludeSubdirectories = true;
          w.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
          w.Created += Add;
          w.Changed += Add;
          w.EnableRaisingEvents = true;
          foreach (var f in Today())
            Poll(f, 0, true);
          long next = 0;
          alive = true;
          while (enabled && !Companion.done)
          {
            long now = Companion.time.ElapsedMilliseconds;
            HashSet<string> batch;
            lock (dirty)
            {
              batch = new HashSet<string>(dirty, StringComparer.OrdinalIgnoreCase);
              dirty.Clear();
            }

            if (now >= next)
            {
              foreach (var f in Today())
                batch.Add(f);
              foreach (var kv in traces)
                if (kv.Value != null && kv.Value.job.running)
                  batch.Add(kv.Key);
              next = now + 600;
            }

            foreach (var f in batch)
              Poll(f, now, false);
            current = Pick(now);
            Thread.Sleep(120);
          }
        }
      }
      catch (Exception)
      {
        Thread.Sleep(1200);
      }
    }
  }
}
