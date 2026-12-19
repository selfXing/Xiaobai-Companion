using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using SherpaOnnx;

// Private child process. Input is a live mode number or an in-memory test
// block. Output contains onset, completion and UTF-8 transcripts only.
// Standard input EOF shuts down the microphone even if the owner crashed.
internal sealed class ListenHost
{
  const int Rate = 16000, Block = 512;
  static volatile bool running = true;
  static volatile int request = -1;
  static readonly BlockingCollection<byte[]> testFeed = new BlockingCollection<byte[]>(320);
  static readonly TextWriter output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII)
  {
    AutoFlush = true
  };
  static void Input(bool test)
  {
    try
    {
      using (var r = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII))
      {
        string cmd;
        while ((cmd = r.ReadLine()) != null && cmd != "END")
        {
          int v;
          if (cmd.Length <= 11 && Int32.TryParse(cmd, out v) && v >= 0)
          {
            request = v;
            continue;
          }

          if (test && cmd.StartsWith("A") && cmd.Length < 1700)
          {
            byte[] b = Convert.FromBase64String(cmd.Substring(1));
            if (b.Length == Block * 2)
            {
              testFeed.Add(b);
              continue;
            }
          }

          break;
        }
      }
    }
    catch (Exception)
    {
    }
    finally
    {
      running = false;
      testFeed.CompleteAdding();
    }
  }

  [StructLayout(LayoutKind.Sequential, Pack = 2)]
  struct Format
  {
    internal ushort format, channels;
    internal uint rate, bytes;
    internal ushort block, bits, extra;
  }

  [StructLayout(LayoutKind.Sequential)]
  struct Header
  {
    internal IntPtr data;
    internal uint capacity, count;
    internal UIntPtr tag;
    internal uint flags, loops;
    internal IntPtr next;
    internal UIntPtr reserved;
  }

  [DllImport("winmm.dll")]
  static extern uint waveInOpen(out IntPtr dev, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
  [DllImport("winmm.dll")]
  static extern uint waveInPrepareHeader(IntPtr dev, IntPtr header, uint size);
  [DllImport("winmm.dll")]
  static extern uint waveInUnprepareHeader(IntPtr dev, IntPtr header, uint size);
  [DllImport("winmm.dll")]
  static extern uint waveInAddBuffer(IntPtr dev, IntPtr header, uint size);
  [DllImport("winmm.dll")]
  static extern uint waveInStart(IntPtr dev);
  [DllImport("winmm.dll")]
  static extern uint waveInReset(IntPtr dev);
  [DllImport("winmm.dll")]
  static extern uint waveInClose(IntPtr dev);
  static void Check(uint code)
  {
    if (code != 0)
      throw new IOException("wave " + code);
  }

  sealed class InputDevice : IDisposable
  {
    const int Count = 24;
    readonly AutoResetEvent signal = new AutoResetEvent(false);
    readonly IntPtr[] blocks = new IntPtr[Count], pointers = new IntPtr[Count];
    readonly uint size = (uint)Marshal.SizeOf(typeof(Header));
    int next, prepared;
    IntPtr device;
    internal void Open()
    {
      var fmt = new Format
      {
        format = 1,
        channels = 1,
        rate = Rate,
        bytes = Rate * 2,
        block = 2,
        bits = 16
      };
      Check(waveInOpen(out device, UInt32.MaxValue, ref fmt, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000));
      for (int i = 0; i < Count; i++)
      {
        blocks[i] = Marshal.AllocHGlobal(Block * 2);
        pointers[i] = Marshal.AllocHGlobal((int)size);
        Marshal.StructureToPtr(new Header { data = blocks[i], capacity = Block * 2 }, pointers[i], false);
        Check(waveInPrepareHeader(device, pointers[i], size));
        prepared++;
        Check(waveInAddBuffer(device, pointers[i], size));
      }

      Check(waveInStart(device));
    }

    internal bool Read(byte[] dest)
    {
      IntPtr ptr = pointers[next];
      var h = (Header)Marshal.PtrToStructure(ptr, typeof(Header));
      if ((h.flags & 1) == 0)
      {
        signal.WaitOne(65);
        return false;
      }

      int n = (int)Math.Min((uint)dest.Length, h.count);
      if (n > 0)
        Marshal.Copy(blocks[next], dest, 0, n);
      if (n < dest.Length)
        Array.Clear(dest, n, dest.Length - n);
      Check(waveInAddBuffer(device, ptr, size));
      next = (next + 1) % Count;
      return n > 0;
    }

    public void Dispose()
    {
      if (device != IntPtr.Zero)
      {
        waveInReset(device);
        for (int i = 0; i < prepared; i++)
          waveInUnprepareHeader(device, pointers[i], size);
        waveInClose(device);
        device = IntPtr.Zero;
      }

      for (int i = 0; i < Count; i++)
      {
        if (pointers[i] != IntPtr.Zero)
          Marshal.FreeHGlobal(pointers[i]);
        if (blocks[i] != IntPtr.Zero)
          Marshal.FreeHGlobal(blocks[i]);
      }

      signal.Dispose();
    }
  }

  static OfflineRecognizerConfig Config()
  {
    var c = new OfflineRecognizerConfig();
    c.ModelConfig.Paraformer.Model = "model.int8.onnx";
    c.ModelConfig.Tokens = "tokens.txt";
    c.ModelConfig.Provider = "cpu";
    c.ModelConfig.NumThreads = 2;
    c.ModelConfig.ModelType = "paraformer";
    return c;
  }

  static VadModelConfig Voice()
  {
    var c = new VadModelConfig();
    c.SampleRate = Rate;
    c.Provider = "cpu";
    c.NumThreads = 1;
    c.SileroVad.Model = "silero_vad.onnx";
    c.SileroVad.Threshold = .45f;
    c.SileroVad.WindowSize = Block;
    c.SileroVad.MinSilenceDuration = .48f;
    c.SileroVad.MinSpeechDuration = .145f;
    c.SileroVad.MaxSpeechDuration = 12f;
    return c;
  }

  static bool Run(bool test)
  {
    if (Marshal.SizeOf(typeof(Header)) != 48 || Marshal.SizeOf(typeof(Format)) != 18)
      return false;
    using (var decoder = new OfflineRecognizer(Config()))
    using (var vad = new VoiceActivityDetector(Voice(), 24))
    using (var input = new InputDevice())
    {
      var floats = new float[Block];
      byte[] data = new byte[Block * 2];
      var clock = Stopwatch.StartNew();
      bool speaking = false;
      int stage = -1;
      long next = 0;
      var recent = new float[Rate * 19];
      long cursor = 0;
      output.WriteLine("LOADED");
      while (running && request < 0 && clock.ElapsedMilliseconds < 15000)
        Thread.Sleep(16);
      if (!running || request < 0)
        return false;
      if (!test)
        input.Open();
      clock.Restart();
      while (running)
      {
        int wanted = request;
        if (wanted != stage)
        {
          stage = wanted;
          vad.Reset();
          vad.Clear();
          speaking = false;
          cursor = 0;
          Array.Clear(recent, 0, recent.Length);
          output.WriteLine("READY " + stage);
        }

        if (test)
        {
          if (!testFeed.TryTake(out data, 50))
            continue;
        }
        else if (!input.Read(data))
        {
          if (clock.ElapsedMilliseconds > 5500)
            throw new IOException();
          continue;
        }

        if (!running)
          break;
        clock.Restart();
        if (request != stage || stage % 4 == 3)
          continue;
        for (int i = 0; i < Block; i++)
          floats[i] = (short)(data[2 * i] | data[2 * i + 1] << 8) / 32768f;
        for (int i = 0; i < Block; i++)
          recent[cursor++ % recent.Length] = floats[i];
        vad.AcceptWaveform(floats);
        if (vad.IsSpeechDetected() && (!speaking || Environment.TickCount - next >= 0))
        {
          speaking = true;
          next = Environment.TickCount + 420L;
          output.WriteLine("HEARD " + stage);
        }

        while (!vad.IsEmpty())
        {
          var region = vad.Front();
          long onset = region.Start;
          var segment = region.Samples;
          vad.Pop();
          speaking = false;
          if (request != stage || !running)
            continue;
          if (segment.Length < 2000 || segment.Length > Rate * 16)
          {
            output.WriteLine("NONE " + stage);
            continue;
          }

          string line;
          using (var st = decoder.CreateStream())
          {
            // Consonants like the x in Xiao often precede the detected vowel.
            // Restore a short pre-roll without crossing a wake/turn boundary.
            var signal = new float[segment.Length + 5600];
            long lead = Math.Max(0, onset - 3840);
            if (onset >= 0 && onset < cursor && lead >= cursor - recent.Length)
              for (long i = lead; i < onset; i++)
                signal[3840 + i - onset] = recent[i % recent.Length];
            Array.Copy(segment, 0, signal, 3840, segment.Length);
            st.AcceptWaveform(Rate, signal);
            decoder.Decode(st);
            line = (st.Result.Text ?? "").Trim();
          }

          if (stage != request || !running)
            continue;
          if (line.Length == 0 || line.Length > 280)
          {
            output.WriteLine("NONE " + stage);
            continue;
          }

          output.WriteLine("TEXT " + stage + " " + Convert.ToBase64String(Encoding.UTF8.GetBytes(line)));
        }
      }
    }

    return true;
  }

  static int Main(string[] args)
  {
    if (args.Length != 1 || (args[0] != "--microphone" && args[0] != "--memory") || !Console.IsInputRedirected || !Console.IsOutputRedirected)
      return 1;
    bool test = args[0] == "--memory";
    var thread = new Thread(delegate ()
    {
      Input(test);
    })
    {
      IsBackground = true
    };
    thread.Start();
    try
    {
      return Run(test) ? 0 : 1;
    }
    catch (Exception)
    {
      try
      {
        output.WriteLine("ERROR");
      }
      catch (Exception)
      {
      }

      return 2;
    }
    finally
    {
      running = false;
    }
  }
}
