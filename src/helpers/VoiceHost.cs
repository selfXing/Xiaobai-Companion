using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Threading;
using SherpaOnnx;

// Offline speech worker. Input is a voice number plus UTF-8 speech text
// (base64 for the line transport). Output is a sequence of PCM wave files
// in a binary pipe terminated by a zero length. No file or network output.
internal static class VoiceHost
{
  internal static OfflineTtsConfig Config()
  {
    var cfg = new OfflineTtsConfig();
    cfg.Model.NumThreads = 3;
    cfg.Model.Provider = "cpu";
    cfg.Model.Debug = 0;
    cfg.Model.Kokoro.Model = "model.onnx";
    cfg.Model.Kokoro.Voices = "voices.bin";
    cfg.Model.Kokoro.Tokens = "tokens.txt";
    cfg.Model.Kokoro.Lexicon = "lexicon-us-en.txt,lexicon-zh.txt";
    cfg.Model.Kokoro.LengthScale = 1.0f;
    cfg.MaxNumSentences = 1;
    cfg.SilenceScale = .72f;
    cfg.RuleFsts = "phone-zh.fst,date-zh.fst,number-zh.fst";
    return cfg;
  }

  static readonly int[] speakers =
  {
    40,
    54,
    23
  };
  static readonly float[] speed =
  {
    1.105f,
    1.09f,
    1.055f
  };
  static IEnumerable<string> Sentences(string text)
  {
    var sb = new StringBuilder();
    for (int i = 0; i < text.Length; i++)
    {
      char c = text[i];
      sb.Append(c);
      bool stop = "。！？!?；\n".IndexOf(c) >= 0;
      bool pause = "，,、：…".IndexOf(c) >= 0;
      if (!char.IsHighSurrogate(c) && ((stop && sb.Length >= 5) || (pause && sb.Length >= 22) || sb.Length >= 48))
      {
        string phrase = sb.ToString().Trim();
        sb.Clear();
        if (phrase.Length > 0)
          yield return phrase;
      }
    }

    if (sb.Length > 0 && !String.IsNullOrWhiteSpace(sb.ToString()))
      yield return sb.ToString().Trim();
  }

  static byte[] Wave(float[] pcm, int rate, int pause)
  {
    // Keep syllable attacks and releases, shorten the extra zero padding
    // between separate model runs. No pitch transposition.
    int first = 0, last = pcm.Length - 1;
    while (first < last && Math.Abs(pcm[first]) < .011f)
      first++;
    while (last > first && Math.Abs(pcm[last]) < .008f)
      last--;
    first = Math.Max(0, first - rate * 65 / 1000);
    last = Math.Min(pcm.Length, last + rate * 107 / 1000);
    if (last - first < rate / 14)
      throw new InvalidDataException();
    int silence = rate * pause / 1000, n = last - first;
    float peak = .01f;
    for (int j = first; j < last; j++)
      peak = Math.Max(peak, Math.Abs(pcm[j]));
    float gain = Math.Min(1.32f, .935f / peak);
    int len = (n + silence) * 2;
    using (var bytes = new MemoryStream(44 + len))
    using (var w = new BinaryWriter(bytes))
    {
      w.Write(0x46464952);
      w.Write(36 + len);
      w.Write(0x45564157);
      w.Write(0x20746D66);
      w.Write(16);
      w.Write((short)1);
      w.Write((short)1);
      w.Write(rate);
      w.Write(rate * 2);
      w.Write((short)2);
      w.Write((short)16);
      w.Write(0x61746164);
      w.Write(len);
      for (int k = 0; k < n; k++)
      {
        float fade = Math.Min(1f, Math.Min((float)k / 128, (float)(n - 1 - k) / 240));
        w.Write((short)(Math.Max(-1f, Math.Min(1f, pcm[k + first] * gain * fade)) * 32765));
      }

      w.Write(new byte[silence * 2]);
      w.Flush();
      return bytes.ToArray();
    }
  }

  [STAThread]
  static int Main()
  {
    try
    {
      using (var tts = new OfflineTts(Config()))
      using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8, true, 4096))
      using (var output = new BinaryWriter(Console.OpenStandardOutput()))
      {
        if (tts.NumSpeakers < 55 || tts.SampleRate != 24000)
          return 2;
        output.Write(0x314F5658);
        output.Flush();
        string line;
        while ((line = input.ReadLine()) != null)
        {
          if (line.Length < 3 || line.Length > 6000)
            return 3;
          int choice = line[0] - '0';
          if (choice < 0 || choice >= speakers.Length || line[1] != '\t')
            return 3;
          string text = Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(2)));
          if (text.Length > 260)
            return 3;
          int emitted = 0;
          foreach (string part in Sentences(text))
          {
            bool ask = part.EndsWith("？") || part.EndsWith("?");
            bool excited = part.EndsWith("！") || part.EndsWith("!");
            var data = tts.Generate(part, speed[choice] + (excited ? .024f : ask ? -.015f : 0f), speakers[choice]);
            try
            {
              if (data.NumSamples <= 0 || data.NumSamples > 24000 * 38)
                continue;
              byte[] wave = Wave(data.Samples, data.SampleRate, ask ? 168 : excited ? 106 : 158);
              output.Write(wave.Length);
              output.Write(wave);
              output.Flush();
              emitted++;
            }
            finally
            {
              data.Dispose();
            }
          }

          output.Write(emitted == 0 ? -1 : 0);
          output.Flush();
        }
      }

      return 0;
    }
    catch (Exception)
    {
      return 4;
    }
  }
}
