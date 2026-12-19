using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class LocalBrain
{
  readonly string folder, bin;
  static readonly string[] files =
  {
    "ggml-base.dll 71ECE3F497486A5CD3C08893039B0AE44A8EAE3833C157B7EF55E475BA3892C1",
    "ggml-cpu-alderlake.dll 3BCF7F7D7F01101E189CBB5758FC33AC9E0F3241D6F9134C1EE792B47077CF90",
    "ggml-cpu-haswell.dll F172CFFA8600ADE4D46D8C0EA403C5F3159B48D589202CFB058A6BEFD2355C77",
    "ggml-cpu-sse42.dll 4B80A936290EF3A493569C122AE7B0751CB56FD721640C9D70592A9F83A771D8",
    "ggml-cpu-x64.dll D23CD00A3FE8EED14F99B91A73187F2D1E900D0DDFB8673780159D14E223D416",
    "ggml.dll 7E929A23A5C800668D81862AAD853286CF23C828651BF8ADFEF38567C85FD3D7",
    "libomp.dll 1E4222F195D84E7355109D778E751DFE3C085E42C947F7FE3D7853181329DD40",
    "llama-common.dll 953A9C36DB72F4EDC162A728EF9CB9B02DA7D85BBB0D1B0EAEB031A552361EBB",
    "llama-completion-impl.dll B10E3CA0050FA1B18BA0D8F5F4710C85AF2AA19563C1FA562353D39FD71F54B7",
    "llama-completion.exe 3BEA3A2ED9A75A57DAEB5148886D4811FE62D45F4D12D851750E0A0FCFCC995D",
    "llama.dll 626C7A7D36AF55E49EAFAFA7027006D3ACCE3514330BE559D9C49376D7251D8E"
  };
  readonly Dictionary<string, long> verified = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
  internal string Root
  {
    get
    {
      return Path.GetDirectoryName(folder);
    }
  }

  public LocalBrain(string root)
  {
    folder = Path.Combine(root, "伙伴对话");
    bin = Path.Combine(folder, "bin");
  }

  internal bool Available
  {
    get
    {
      return File.Exists(Path.Combine(folder, "xiaobai.gguf")) && File.Exists(Path.Combine(bin, "llama-completion.exe"));
    }
  }

  void Check(string path, string hash)
  {
    var info = new FileInfo(path);
    if (!info.Exists)
      throw new FileNotFoundException();
    long stamp = info.LastWriteTimeUtc.Ticks ^ info.Length, known;
    if (verified.TryGetValue(path, out known) && known == stamp)
      return;
    using (var sha = SHA256.Create())
    using (var f = File.OpenRead(path))
    {
      string actual = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
      if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException();
    }

    verified[path] = stamp;
  }

  internal void Verify()
  {
    Check(Path.Combine(folder, "xiaobai.gguf"), "74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db");
    var allow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var row in files)
    {
      string[] items = row.Split(' ');
      allow.Add(items[0]);
      Check(Path.Combine(bin, items[0]), items[1]);
    }

    foreach (var path in Directory.GetFiles(bin, "*.dll"))
      if (!allow.Contains(Path.GetFileName(path)))
        throw new InvalidDataException();
  }

  internal static string Clean(string s, int limit)
  {
    s = (s ?? "").Replace("<|", "〈｜").Replace("|>", "｜〉").Replace("\0", "").Trim();
    if (s.Length > limit)
      s = s.Substring(0, limit - (Char.IsHighSurrogate(s[limit - 1]) ? 1 : 0));
    return s;
  }

  internal static string Format(string system, IList<string> recent, string text)
  {
    var prompt = new StringBuilder();
    prompt.Append("<|im_start|>system\n").Append(Clean(system, 396)).Append("<|im_end|>\n");
    int start = Math.Max(0, recent.Count - 6);
    for (int i = start; i < recent.Count; i++)
      prompt.Append("<|im_start|>").Append(i % 2 == 0 ? "user" : "assistant").Append('\n').Append(Clean(recent[i], 82)).Append("<|im_end|>\n");
    prompt.Append("<|im_start|>user\n").Append(Clean(text, 280)).Append("<|im_end|>\n<|im_start|>assistant\n");
    return prompt.ToString();
  }

  internal static string Pretty(string raw)
  {
    string result = raw.Trim();
    foreach (var marker in new[]
    {
      "[end of text]",
      "<|im_end|>",
      "<|endoftext|>",
      "<|im_start|>",
      "\nuser\n",
      "<think>"
    }

    )
    {
      int pos = result.IndexOf(marker, StringComparison.Ordinal);
      if (pos >= 0)
        result = result.Substring(0, pos);
    }

    result = result.Trim();
    if (result.StartsWith("小白："))
      result = result.Substring(3).TrimStart();
    if (result.Length > 196)
    {
      int k = result.LastIndexOfAny(new[] { '。', '！', '？', '～' }, Math.Min(195, result.Length - 1));
      result = k >= 30 ? result.Substring(0, k + 1) : Clean(result, 186) + "…";
    }

    return result;
  }

  // No listener, shell, command prompt text or prompt temp files. The
  // worker only sees its user-scoped, transient input pipe and a fixed
  // local model path. Its answer is display-only and cannot trigger actions.
  internal string Generate(string prompt, CancellationToken stop)
  {
    stop.ThrowIfCancellationRequested();
    Verify();
    stop.ThrowIfCancellationRequested();
    string name = "Xiaobai-" + Guid.NewGuid().ToString("N");
    var acl = new PipeSecurity();
    using (var identity = WindowsIdentity.GetCurrent())
      acl.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
    var utf = new UTF8Encoding(false);
    using (var pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 16384, acl))
    using (var p = new Process())
    {
      var opts = new ProcessStartInfo
      {
        FileName = Path.Combine(bin, "llama-completion.exe"),
        WorkingDirectory = bin,
        Arguments = @"-m ../xiaobai.gguf -t 3 -c 2048 -n 132 --no-conversation --no-display-prompt --no-escape --offline --no-warmup --simple-io --no-perf --temp 0.49 --top-k 25 --top-p 0.88 --repeat-penalty 1.13 --log-verbosity 1 -f \\.\pipe\" + name,
        UseShellExecute = false,
        CreateNoWindow = true,
        WindowStyle = ProcessWindowStyle.Hidden,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = utf,
        StandardErrorEncoding = utf
      };
      opts.EnvironmentVariables.Clear();
      foreach (var key in new[]
      {
        "SystemRoot",
        "Temp",
        "TMP",
        "WINDIR",
        "LOCALAPPDATA",
        "USERPROFILE",
        "NUMBER_OF_PROCESSORS",
        "PROCESSOR_ARCHITECTURE"
      }

      )
      {
        var v = Environment.GetEnvironmentVariable(key);
        if (v != null)
          opts.EnvironmentVariables[key] = v;
      }

      opts.EnvironmentVariables["PATH"] = bin + ";" + Environment.SystemDirectory;
      opts.EnvironmentVariables["OMP_NUM_THREADS"] = "3";
      p.StartInfo = opts;
      var waiting = pipe.BeginWaitForConnection(null, null);
      if (!p.Start())
        throw new IOException();
      try
      {
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        var watch = Stopwatch.StartNew();
        while (!waiting.AsyncWaitHandle.WaitOne(60))
        {
          stop.ThrowIfCancellationRequested();
          if (p.HasExited || watch.ElapsedMilliseconds > 6000)
            throw new IOException();
        }

        pipe.EndWaitForConnection(waiting);
        var data = utf.GetBytes(prompt);
        pipe.Write(data, 0, data.Length);
        pipe.Flush();
        pipe.Dispose();
        while (!p.WaitForExit(85))
        {
          stop.ThrowIfCancellationRequested();
          if (watch.ElapsedMilliseconds > 38000)
            throw new TimeoutException();
        }

        Task.WaitAll(new Task[] { output, error }, 1800);
        stop.ThrowIfCancellationRequested();
        if (p.ExitCode != 0 || !output.IsCompleted)
          throw new IOException();
        string result = Pretty(output.Result);
        if (result.Length == 0)
          throw new InvalidDataException();
        return result;
      }
      finally
      {
        try
        {
          if (!p.HasExited)
          {
            p.Kill();
            p.WaitForExit(1200);
          }
        }
        catch (InvalidOperationException)
        {
        }
      }
    }
  }
}

internal sealed class Memories
{
  readonly string path;
  internal readonly List<string> notes = new List<string>();
  internal bool unavailable;
  internal Memories(string folder)
  {
    path = Path.Combine(folder, "memories.bin");
    try
    {
      if (File.Exists(path))
      {
        byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        foreach (var entry in Encoding.UTF8.GetString(data).Split('\n'))
          if (entry.Length > 0 && notes.Count < 20)
            notes.Add(entry);
      }
    }
    catch (Exception)
    {
      unavailable = true;
    }
  }

  bool Save()
  {
    try
    {
      if (notes.Count == 0)
      {
        if (File.Exists(path))
          File.Delete(path);
        unavailable = false;
        return true;
      }

      string text = String.Join("\n", notes.ToArray());
      var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser);
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      File.WriteAllBytes(path + ".tmp", data);
      if (File.Exists(path))
        File.Replace(path + ".tmp", path, null);
      else
        File.Move(path + ".tmp", path);
      return true;
    }
    catch (Exception)
    {
      return false;
    }
  }

  internal bool Remember(string s)
  {
    if (unavailable)
      return false;
    s = LocalBrain.Clean(s.Replace('\n', ' ').Replace('\r', ' '), 96);
    if (s == "" || notes.Count >= 20 && !notes.Contains(s))
      return false;
    if (notes.Contains(s))
      return true;
    notes.Add(s);
    if (Save())
      return true;
    notes.RemoveAt(notes.Count - 1);
    return false;
  }

  internal bool ReplaceNote(int i, string text)
  {
    if (unavailable || i < 0 || i >= notes.Count || String.IsNullOrWhiteSpace(text) || text.Length > 96 || text.Contains("\n"))
      return false;
    string old = notes[i];
    notes[i] = text;
    if (Save())
      return true;
    notes[i] = old;
    return false;
  }

  internal bool Erase(int index)
  {
    if (index >= notes.Count || index < -1)
      return false;
    string[] old = notes.ToArray();
    if (index == -1)
      notes.Clear();
    else
      notes.RemoveAt(index);
    if (Save())
      return true;
    notes.Clear();
    notes.AddRange(old);
    return false;
  }

  internal string Related(string q)
  {
    var top = new List<string>();
    for (int k = notes.Count - 1; k >= 0 && top.Count < 3; k--)
    {
      string item = notes[k];
      for (int j = 0; j + 1 < q.Length; j++)
      {
        string sub = q.Substring(j, 2);
        if (sub != "我想" && sub != "我的" && sub != "今天" && sub != "明天" && sub != "现在" && sub != "小白" && sub != "一个" && sub != "一下" && sub != "我有" && item.Contains(sub))
        {
          top.Add(item);
          break;
        }
      }
    }

    return LocalBrain.Clean(String.Join("。", top.ToArray()), 132);
  }

  internal string Recall(string q)
  {
    var top = new List<string>();
    for (int k = notes.Count - 1; k >= 0 && top.Count < 3; k--)
    {
      string item = notes[k];
      for (int j = 0; j + 1 < q.Length; j++)
        if (item.Contains(q.Substring(j, 2)))
        {
          top.Add(item);
          break;
        }
    }

    for (int k = notes.Count - 1; k >= 0 && top.Count < 3; k--)
      if (!top.Contains(notes[k]))
        top.Add(notes[k]);
    return LocalBrain.Clean(String.Join("。", top.ToArray()), 132);
  }
}
