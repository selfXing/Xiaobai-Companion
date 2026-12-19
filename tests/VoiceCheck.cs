using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

class VoiceCheck
{
  static void Check(bool ok, string label)
  {
    if (!ok)
      throw new Exception(label);
    Console.WriteLine(label + " PASS");
  }

  static void WriteSample(List<byte[]> parts, string path)
  {
    byte[] header = new byte[44];
    Array.Copy(parts[0], 0, header, 0, 44);
    int len = 0;
    foreach (var f in parts)
      len += f.Length - 44;
    Buffer.BlockCopy(BitConverter.GetBytes(len + 36), 0, header, 4, 4);
    Buffer.BlockCopy(BitConverter.GetBytes(len), 0, header, 40, 4);
    using (var output = File.Create(path))
    {
      output.Write(header, 0, 44);
      foreach (var wave in parts)
        output.Write(wave, 44, wave.Length - 44);
    }
  }

  static int Main(string[] args)
  {
    try
    {
      string clean = VoiceLink.ForSpeech("**小白**，读[故事](https://example.org/)吧 🐲  https://example.com/boop  ");
      Check(!clean.Contains("*") && !clean.Contains("http") && clean.Contains("故事"), "clean markdown/links");
      Check(VoiceLink.ForSpeech("🌟★★") == "", "skip symbols");
      var full = new List<byte[]>();
      using (var link = new VoiceLink(args[1]))
      {
        Check(link.Available, "voice pack");
        var watch = Stopwatch.StartNew();
        link.Prepare();
        foreach (int i in VoiceLink.order)
        {
          Console.WriteLine("start " + VoiceLink.names[i] + " at " + watch.ElapsedMilliseconds + "ms");
          var parts = new List<byte[]>();
          link.RenderForCheck(VoiceLink.Sample, i, wave =>
          {
            if (parts.Count == 0)
              Console.WriteLine("first " + watch.ElapsedMilliseconds + "ms");
            if (wave.Length < 2000 || BitConverter.ToInt32(wave, 24) != 24000 || wave[22] != 1 || wave[34] != 16 || BitConverter.ToInt32(wave, 40) + 44 != wave.Length)
              throw new Exception("invalid PCM");
            parts.Add(wave);
          });
          Check(parts.Count == 2, "two phrases " + i);
          WriteSample(parts, Path.Combine(args[0], "preview" + i + ".wav"));
          if (full.Count > 0)
            full.Add(new byte[44 + 26400]);
          full.AddRange(parts);
        }

        WriteSample(full, Path.Combine(args[0], "voice-sample.wav"));
        Check(!link.Playing, "no system audio playback");
        var gate = new ManualResetEventSlim();
        bool canceled = false;
        Task task = Task.Run(() =>
        {
          try
          {
            link.RenderForCheck("我们来讲一个关于星星的故事吧。今天的云朵长了一对白色的翅膀，它飞到了大海上。", 0, chunk =>
            {
              gate.Set();
            });
          }
          catch (OperationCanceledException)
          {
            canceled = true;
          }
        });
        Check(gate.Wait(13000), "chunks pipelined");
        link.Stop();
        Check(task.Wait(3800) && canceled, "cancel during generation");
        int bytes = 0;
        link.RenderForCheck("小白在这里。", 0, x => bytes += x.Length);
        Check(bytes > 6000, "restart after cancellation");
        if (args.Length > 2 && args[2] == "--idle")
        {
          var field = typeof(VoiceLink).GetField("child", BindingFlags.NonPublic | BindingFlags.Instance);
          var p = (Process)field.GetValue(link);
          int id = p.Id;
          using (var worker = Process.GetProcessById(id))
            Check(worker.WaitForExit(52000), "idle worker released");
        }

        return 0;
      }
    }
    catch (Exception e)
    {
      Console.WriteLine(e);
      return 1;
    }
  }
}
