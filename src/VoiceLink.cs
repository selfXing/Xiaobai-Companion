using System;
using System.Media;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Diagnostics;

internal sealed class VoiceLink : IDisposable
{
  internal static readonly string[] names =
  {
    "清甜",
    "元气",
    "软萌"
  };
  internal const int DefaultVoice = 2;
  internal static readonly int[] order =
  {
    DefaultVoice,
    0,
    1
  };
  internal const string Sample = "你听，外面好像下雨了。靠近一点，我用小翅膀帮你挡雨呀！";
  static readonly string[] files =
  {
    "date-zh.fst|59154|EB8AA079AE3CB81D8F4404992F39D61A0CB990947512B5B8D1E54D1F6980E718",
    "lexicon-us-en.txt|5956885|7DAAAB53A181BE9885B853A8582BF1838186317E5DADACBCEF9C426D6FA0DA14",
    "lexicon-zh.txt|2120131|FEA060803DB3E59193987F1A3436F56917BDA09F3B3595B6588E46AE60CEBF93",
    "model.onnx|325561476|99DB0BC8FD0C5033D249FE922DB16768B71B4A6B26CFD93D206FBF66C76EFB5F",
    "number-zh.fst|64482|743F402181FCFEBF76CC2F0546B71FA26476E626FBE4E460FB7B4C3A7A8BD5BD",
    "onnxruntime.dll|17799168|7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25",
    "phone-zh.fst|88630|1AC2B6FA56B1442320C4DE7DB08353BAB8963A2B57F365EEBCDD3A2D3562F8D7",
    "sherpa-onnx-c-api.dll|5864960|ED3560D8ABD22766F97C873C00E51701FA92BE2A2B9A20646E21A8CDE681FB6A",
    "sherpa-onnx.dll|56832|07D1ECB38C5FD1FE066F6070D3436007B2704167B766D1231BF7F52F6999946B",
    "tokens.txt|1111|931AB2DF2400CD65D580A22402024C2347CED8AE9EA300E545144B1AACC48E14",
    HelperAssets.Voice,
    "voices.bin|53790720|E64A5A581D8C2A350D848F51C3121657CD83AA07ED6109172177345874A7244C"
  };
  readonly string root;
  readonly Action<byte[]> audioSink;
  readonly Dictionary<string, long> stamp = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
  readonly object single = new object (), state = new object ();
  volatile bool disposed;
  int revision;
  Process child;
  SoundPlayer player;
  internal Action<byte[], long> pulse;
  void Signal(byte[] data)
  {
    var f = pulse;
    if (f != null)
      f(data, Companion.time.ElapsedMilliseconds);
  }

  BinaryReader pipe;
  Timer idle;
  internal VoiceLink(string basePath, Action<byte[]> output = null)
  {
    audioSink = output;
    root = Path.Combine(basePath, "伙伴对话", "voice");
    idle = new Timer(delegate
    {
      Retire();
    }, null, Timeout.Infinite, Timeout.Infinite);
  }

  internal bool Available
  {
    get
    {
      return File.Exists(Path.Combine(root, "VoiceHost.exe")) && File.Exists(Path.Combine(root, "model.onnx"));
    }
  }

  internal static string ForSpeech(string raw)
  {
    string s = LocalBrain.Clean(raw, 1250);
    s = Regex.Replace(s, @"(?s)\x60\x60\x60.*?(?:\x60\x60\x60|$)|\x60[^\x60]*\x60", " ");
    s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
    s = Regex.Replace(s, @"(?i)https?://[a-z0-9%\._\-:/?&=+#~]+", " ");
    s = Regex.Replace(s, @"[\uD800-\uDBFF][\uDC00-\uDFFF]|[*#>_~～|◆★☆♡♥●·•]", " ");
    s = s.Replace("……", "，").Replace("——", "，").Replace("\r", "").Replace("\n", "。");
    s = Regex.Replace(s, @"\s+", " ").Trim();
    s = Regex.Replace(s, @"[，,。！？!?；]{2,}", "。");
    s = Regex.Replace(s, @"(?i)\bcodex\b", "Code X");
    if (!Regex.IsMatch(s, @"[\p{L}\p{Nd}]"))
      return "";
    if (s.Length > 210)
    {
      int end = s.LastIndexOfAny(new[] { '。', '！', '？', '，', '；' }, 209);
      s = s.Substring(0, end > 85 ? end : 206) + "。";
    }

    return s;
  }

  void Verify()
  {
    var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (string entry in files)
    {
      var part = entry.Split('|');
      string path = Path.Combine(root, part[0]);
      all.Add(part[0]);
      var file = new FileInfo(path);
      if (!file.Exists || file.Length != Int64.Parse(part[1]))
        throw new InvalidDataException();
      long mark = file.LastWriteTimeUtc.Ticks, known;
      if (stamp.TryGetValue(path, out known) && mark == known)
        continue;
      using (var src = File.OpenRead(path))
      using (var sha = SHA256.Create())
      {
        if (BitConverter.ToString(sha.ComputeHash(src)).Replace("-", "") != part[2])
          throw new InvalidDataException();
      }

      stamp[path] = mark;
    }

    foreach (var file in Directory.GetFiles(root, "*.dll"))
      if (!all.Contains(Path.GetFileName(file)))
        throw new InvalidDataException();
  }

  internal bool Playing
  {
    get
    {
      lock (state)
        return player != null || working;
    }
  }

  bool working;
  bool Current(int version)
  {
    return !disposed && version == Volatile.Read(ref revision);
  }

  void Check(int version)
  {
    if (disposed || (version != -1 && !Current(version)))
      throw new OperationCanceledException();
  }

  void Open(int version)
  {
    Check(version);
    if (child != null && !child.HasExited)
      return;
    CloseWorker();
    Verify();
    Check(version);
    var info = new ProcessStartInfo
    {
      FileName = Path.Combine(root, "VoiceHost.exe"),
      WorkingDirectory = root,
      UseShellExecute = false,
      CreateNoWindow = true,
      WindowStyle = ProcessWindowStyle.Hidden,
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true
    };
    info.EnvironmentVariables.Clear();
    foreach (string k in new[]
    {
      "SystemRoot",
      "TEMP",
      "TMP",
      "WINDIR",
      "NUMBER_OF_PROCESSORS",
      "PROCESSOR_ARCHITECTURE"
    }

    )
    {
      string value = Environment.GetEnvironmentVariable(k);
      if (value != null)
        info.EnvironmentVariables[k] = value;
    }

    info.EnvironmentVariables["PATH"] = root + ";" + Environment.SystemDirectory;
    info.EnvironmentVariables["OMP_NUM_THREADS"] = "3";
    child = Process.Start(info);
    if (child == null)
      throw new IOException();
    child.ErrorDataReceived += delegate
    {
    };
    child.BeginErrorReadLine();
    pipe = new BinaryReader(child.StandardOutput.BaseStream);
    if (Next(version) != 0x314F5658)
      throw new InvalidDataException();
  }

  int Next(int version)
  {
    var stream = pipe;
    var pending = Task.Run(() => stream.ReadInt32());
    var watch = Stopwatch.StartNew();
    try
    {
      while (!pending.Wait(75))
      {
        Check(version);
        if (watch.ElapsedMilliseconds > 34500)
          throw new TimeoutException();
      }

      Check(version);
      return pending.Result;
    }
    finally
    {
      if (!pending.IsCompleted)
        pending.ContinueWith(t =>
        {
          var ignored = t.Exception;
        }, TaskContinuationOptions.OnlyOnFaulted);
    }
  }

  void Play(byte[] bytes, int version)
  {
    using (var data = new MemoryStream(bytes, false))
    using (var sound = new SoundPlayer(data))
    {
      lock (state)
      {
        Check(version);
        player = sound;
      }

      try
      {
        sound.Load();
        lock (state)
        {
          Check(version);
          Signal(bytes);
        }

        sound.PlaySync();
      }
      finally
      {
        lock (state)
          if (player == sound)
          {
            Signal(null);
            player = null;
          }
      }
    }
  }

  void Work(int version, string text, int sid, Action<byte[]> receive)
  {
    lock (single)
    {
      try
      {
        Check(version);
        Open(version);
        Check(version);
        if (String.IsNullOrEmpty(text))
          return;
        var message = Encoding.ASCII.GetBytes(sid + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) + "\n");
        var channel = child.StandardInput.BaseStream;
        channel.Write(message, 0, message.Length);
        channel.Flush();
        int count = 0;
        for (;;)
        {
          int n = Next(version);
          if (n == 0 && count > 0)
            break;
          if (n < 45 || n > 2000000 || count >= 65)
            throw new InvalidDataException();
          byte[] data = pipe.ReadBytes(n);
          Check(version);
          if (data.Length != n || BitConverter.ToInt32(data, 0) != 0x46464952)
            throw new InvalidDataException();
          if (receive != null)
          {
            try
            {
              lock (state)
              {
                Check(version);
                Signal(data);
              }

              receive(data);
            }
            finally
            {
              Signal(null);
            }
          }
          else
            Play(data, version);
          count++;
        }
      }
      catch
      {
        CloseWorker();
        throw;
      }
      finally
      {
        lock (state)
        {
          if (Current(version))
          {
            working = false;
            idle.Change(42000, Timeout.Infinite);
          }
        }
      }
    }
  }

  void CloseWorker()
  {
    var proc = child;
    child = null;
    if (proc == null)
      return;
    try
    {
      proc.StandardInput.Close();
    }
    catch (Exception)
    {
    }

    try
    {
      if (!proc.HasExited && !proc.WaitForExit(125))
      {
        proc.Kill();
        proc.WaitForExit(700);
      }
    }
    catch (Exception)
    {
    }

    try
    {
      if (pipe != null)
        pipe.Dispose();
    }
    catch (Exception)
    {
    }

    pipe = null;
    proc.Dispose();
  }

  void Retire()
  {
    lock (single)
    {
      lock (state)
      {
        if (working && !disposed)
          return;
      }

      CloseWorker();
    }
  }

  internal void Stop()
  {
    lock (state)
    {
      Interlocked.Increment(ref revision);
      working = false;
      Signal(null);
      if (player != null)
        try
        {
          player.Stop();
        }
        catch (Exception)
        {
        }

      if (!disposed)
        idle.Change(42000, Timeout.Infinite);
    }
  }

  // Load the model while a text reply is generated, only for the current
  // window with automatic reading turned on. No speech or audio is queued.
  internal void Prepare()
  {
    if (disposed || !Available)
      return;
    Task.Run(delegate
    {
      lock (single)
      {
        lock (state)
        {
          if (disposed || working)
            return;
        }

        try
        {
          Open(-1);
        }
        catch (Exception)
        {
          CloseWorker();
        }

        lock (state)
        {
          if (!disposed && !working)
            idle.Change(42000, Timeout.Infinite);
        }
      }
    });
  }

  internal void Say(string raw, int sid, Action<bool> done)
  {
    string text = ForSpeech(raw);
    if (disposed || text == "")
      return;
    int version;
    lock (state)
    {
      if (disposed)
        return;
      Stop();
      version = revision;
      working = true;
      idle.Change(Timeout.Infinite, Timeout.Infinite);
    }

    Task.Run(delegate
    {
      bool ok = false;
      try
      {
        Work(version, text, sid, audioSink);
        ok = true;
      }
      catch (Exception)
      {
      }

      if (done != null && Current(version))
        done(ok);
    });
  }

  internal void RenderForCheck(string raw, int sid, Action<byte[]> receive)
  {
    if (receive == null)
      throw new ArgumentNullException("receive");
    int version;
    lock (state)
    {
      if (disposed)
        throw new ObjectDisposedException("VoiceLink");
      Stop();
      version = revision;
      working = true;
      idle.Change(Timeout.Infinite, Timeout.Infinite);
    }

    Work(version, ForSpeech(raw), sid, receive);
  }

  public void Dispose()
  {
    if (disposed)
      return;
    lock (state)
    {
      disposed = true;
      Stop();
      idle.Dispose();
    }

    Task.Run((Action)Retire);
  }
}
