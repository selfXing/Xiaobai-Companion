using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;

// Starts only in a live conversation chosen by the user. The optional
// in-memory test input is a different child mode and cannot open a device.
internal sealed class HearingLink : IDisposable
{
  internal static readonly string[] assets =
  {
    "model.int8.onnx|81828675|3EF6C19369B912F7CAF3CEF8E545C5CCD1A33D9D7EC792A46668DC41C4B229EC",
    "tokens.txt|75352|4B2D964E18B9CF139B473003B6698FB2ED9A2A5EC55B93DAA677B28F578897AA",
    "silero_vad.onnx|2327524|2623A2953F6FF3D2C1E61740C6CDB7168133479B267DFEF114A4A3CC5BDD788F",
    HelperAssets.Hearing,
    "onnxruntime.dll|17799168|7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25",
    "sherpa-onnx-c-api.dll|5864960|ED3560D8ABD22766F97C873C00E51701FA92BE2A2B9A20646E21A8CDE681FB6A",
    "sherpa-onnx.dll|56832|07D1ECB38C5FD1FE066F6070D3436007B2704167B766D1231BF7F52F6999946B"
  };
  readonly object gate = new object ();
  readonly string path;
  readonly bool test;
  Process child;
  volatile bool disposed;
  bool connected;
  int target = -1, generation;
  internal volatile int current = -1;
  internal volatile bool ended;
  internal Action<string, int, string> report;
  internal HearingLink(string folder, bool fromMemory)
  {
    path = folder;
    test = fromMemory;
  }

  internal static string Folder(string root)
  {
    return Path.Combine(root, "伙伴对话", "hearing");
  }

  internal static bool Present(string folder)
  {
    return File.Exists(Path.Combine(folder, "ListenHost.exe")) && File.Exists(Path.Combine(folder, "model.int8.onnx"));
  }

  void CheckFiles()
  {
    var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var item in assets)
    {
      if (disposed)
        return;
      var parts = item.Split('|');
      string name = parts[0];
      known.Add(name);
      var f = new FileInfo(Path.Combine(path, name));
      if (!f.Exists || f.Length != Int64.Parse(parts[1]))
        throw new InvalidDataException();
      using (var s = f.OpenRead())
      using (var hash = SHA256.Create())
      {
        if (BitConverter.ToString(hash.ComputeHash(s)).Replace("-", "") != parts[2])
          throw new InvalidDataException();
      }
    }

    foreach (string f in Directory.GetFiles(path, "*.dll"))
      if (!known.Contains(Path.GetFileName(f)))
        throw new InvalidDataException();
  }

  void Notice(string kind, int version, string text)
  {
    var f = report;
    if (!disposed && f != null)
      f(kind, version, text);
  }

  internal void Begin()
  {
    Task.Run((Action)Worker);
  }

  void Worker()
  {
    Process p = null;
    string error = "校验失败，请检查语音识别组件。";
    try
    {
      CheckFiles();
      if (disposed)
        return;
      error = "无法启动离线识别，请检查语音识别组件。";
      var info = new ProcessStartInfo
      {
        FileName = Path.Combine(path, "ListenHost.exe"),
        WorkingDirectory = path,
        Arguments = test ? "--memory" : "--microphone",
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
        var v = Environment.GetEnvironmentVariable(k);
        if (v != null)
          info.EnvironmentVariables[k] = v;
      }

      info.EnvironmentVariables["PATH"] = path + ";" + Environment.SystemDirectory;
      info.EnvironmentVariables["OMP_NUM_THREADS"] = "2";
      lock (gate)
      {
        if (disposed)
          return;
        p = child = Process.Start(info);
        if (p == null)
          throw new IOException();
        p.ErrorDataReceived += delegate
        {
        };
        p.BeginErrorReadLine();
        p.StandardInput.AutoFlush = true;
      }

      if (p.StandardOutput.ReadLine() != "LOADED")
        throw new IOException();
      lock (gate)
      {
        if (disposed)
          return;
        connected = true;
        if (target >= 0)
          p.StandardInput.WriteLine(current.ToString());
      }

      error = "未能继续收音，请检查麦克风及权限。";
      while (!disposed)
      {
        string s = p.StandardOutput.ReadLine();
        if (s == null || s == "ERROR" || s.Length > 2400)
          break;
        var parts = s.Split(' ');
        int k;
        if (parts.Length < 2 || !Int32.TryParse(parts[1], out k) || k != current)
          continue;
        string text = parts.Length == 3 ? Encoding.UTF8.GetString(Convert.FromBase64String(parts[2])) : "";
        if (text.Length <= 280)
          Notice(parts[0], k, text);
      }
    }
    catch (Exception)
    {
    }
    finally
    {
      lock (gate)
      {
        connected = false;
        child = null;
      }

      if (p != null)
      {
        try
        {
          if (!p.HasExited && !p.WaitForExit(250))
            p.Kill();
        }
        catch (Exception)
        {
        }

        p.Dispose();
      }

      ended = true;
      Notice("LOST", -1, error);
    }
  }

  internal void Stage(int next)
  {
    lock (gate)
    {
      if (disposed || next == target)
        return;
      target = next;
      current = ++generation * 4 + next;
      if (connected)
        child.StandardInput.WriteLine(current.ToString());
    }
  }

  internal void BlockForTest(byte[] bytes)
  {
    if (!test || bytes == null || bytes.Length != 1024)
      throw new InvalidOperationException();
    lock (gate)
    {
      if (!connected || disposed)
        throw new InvalidOperationException();
      child.StandardInput.WriteLine("A" + Convert.ToBase64String(bytes));
    }
  }

  public void Dispose()
  {
    if (disposed)
      return;
    lock (gate)
    {
      disposed = true;
      report = null;
      var p = child;
      if (p == null)
        return;
      try
      {
        p.StandardInput.WriteLine("END");
        p.StandardInput.Close();
      }
      catch (Exception)
      {
      }

      Task.Run(delegate
      {
        try
        {
          if (!p.WaitForExit(500))
            p.Kill();
        }
        catch (Exception)
        {
        }
      });
    }
  }
}

internal sealed partial class ChatWindow
{
  HearingLink ear;
  long loadingEar;
  void StartEar(string folder, bool allowOnline, bool fromMemory)
  {
    if (ended || busy || live.Active || recognizer != null || ear != null || !Visible)
      return;
    if (allowOnline && !route.Linked)
      return;
    try
    {
      StopPlayback();
      var owner = ear = new HearingLink(folder, fromMemory);
      live.Start(ClockMs);
      liveMayLink = allowOnline;
      loadingEar = ClockMs + 22000;
      currentGrammar = requestedGrammar = -1;
      owner.report = (kind, version, text) => Ui(delegate
      {
        if (!live.Active || ear != owner || ended)
          return;
        if (kind == "LOST")
        {
          StopLive(text + " 麦克风已关。");
          return;
        }

        if (owner.current != version)
          return;
        int mode = version % 4;
        if (kind == "READY")
        {
          currentGrammar = mode;
          loadingEar = 0;
          PaintLive();
          return;
        }

        if (currentGrammar != mode)
          return;
        if (kind == "HEARD")
        {
          if (mode == 1)
            live.Detected(ClockMs, "…");
          return;
        }

        if (kind == "NONE")
        {
          if (mode == 1)
            live.Rejected(ClockMs);
          return;
        }

        if (kind != "TEXT")
          return;
        string q = LiveFlow.Plain(text);
        if (q == "结束与聊" || q == "结束雨聊" || q == "结束语音" || q == "结束语了" || q == "结束预聊" || q == "结束聊天" || q == "结束语料")
          q = "结束语聊";
        if (q == "小白听一下" || q == "小白停一停" || q == "小白请停一下" || q == "小白等一下" || q == "小白停下吧")
          q = "小白停一下";
        if (mode == 0 && (q == "小白呀" || q == "小白啊" || q == "小白在忙" || q == "小白子" || q == "小白在嘛"))
          q = "小白";
        bool control = Array.IndexOf(LiveFlow.controls, q) >= 0;
        if (mode == 0 || control)
        {
          LiveResult(q, 1, true);
          return;
        }

        if (mode == 1)
          LiveResult(text, 1, false);
      });
      WatchLive();
      owner.Begin();
    }
    catch (Exception)
    {
      StopLive("离线识别未能启动，麦克风已关。");
    }
  }
}
