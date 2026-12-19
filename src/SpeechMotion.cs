using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;

// 25 animation samples/s derived from the actual mono PCM submitted to
// the player. Keep only quantized mouth positions, never speech data.
internal sealed class VoiceEnvelope
{
  readonly byte[] openings;
  internal readonly long start;
  internal readonly int duration;
  internal VoiceEnvelope(byte[] wave, long clock)
  {
    start = clock;
    if (wave == null || wave.Length < 46 || wave[22] != 1 || wave[34] != 16 || BitConverter.ToInt32(wave, 24) != 24000)
    {
      openings = new byte[0];
      return;
    }

    const int group = 960;
    int n = (wave.Length - 44) / 2;
    duration = n / 24;
    openings = new byte[(n + group - 1) / group];
    double previous = 0;
    for (int i = 0; i < openings.Length; i++)
    {
      int lo = i * group, hi = Math.Min(n, lo + group);
      double sum = 0;
      int crosses = 0, prev = 0;
      for (int j = lo; j < hi; j++)
      {
        int at = 44 + 2 * j;
        int v = (short)(wave[at] | (wave[at + 1] << 8));
        if (j > lo && v * prev < 0)
          crosses++;
        prev = v;
        sum += (double)v * v;
      }

      double rms = Math.Sqrt(sum / Math.Max(1, hi - lo)) / 32768;
      if (rms < .0074)
      {
        previous = 0;
        continue;
      }

      double drive = Math.Max(0, Math.Min(1, (Math.Log10(rms) + 2.07) / 1.37));
      if (crosses > 128)
        drive *= .56;
      double opening = drive > previous ? .86 * drive + .14 * previous : .67 * drive + .33 * previous;
      previous = opening;
      openings[i] = (byte)Math.Max(1, Math.Min(7, Math.Round(7 * opening)));
    }
  }

  internal int At(long now)
  {
    long t = now - start;
    return t < 0 || t >= duration || t / 40 >= openings.Length ? 0 : openings[(int)(t / 40)];
  }
}

internal struct ExpressionFrame
{
  internal int pose, open;
  internal long elapsed;
  internal bool voice, hearing;
  internal int Key
  {
    get
    {
      return pose <= 0 ? 0 : ((pose * 9 + open) * 10000 + (int)(Math.Max(0, elapsed) / (voice ? 40 : 68) % 10000));
    }
  }
}

internal sealed class Performance
{
  internal const int Joy = 178, Shy = 179, Curious = 180, Listen = 181, Orb = 182, Wake = 183, Calm = 184;
  int pose = Calm;
  long since, until = -1;
  bool hearing;
  volatile VoiceEnvelope pcm;
  internal static int Match(string q, string s)
  {
    string v = (q ?? "") + " " + (s ?? "");
    if (Regex.IsMatch(v, "害羞|脸红|可爱|漂亮|喜欢你|想你了|抱抱|摸摸头|贴贴|夸你|亲亲|爱你|不好意思|嘿嘿"))
      return Shy;
    if (Regex.IsMatch(v, "难过|伤心|不开心|别哭|加班|好累|辛苦|压力|不舒服|生病|失眠|焦虑|陪陪我|沮丧|烦恼|别怕"))
      return Listen;
    if (Regex.IsMatch(v, "太棒|开心|恭喜|好耶|成功|做到了|顺利|哈哈|庆祝|完成了|真厉害|好消息|真棒|太好|流星雨"))
      return Joy;
    if (Regex.IsMatch(v, "[？?]|奇怪|好奇|为什么|怎么回事|难道|猜猜"))
      return Curious;
    return Calm;
  }

  internal void React(string question, string answer, long now)
  {
    pose = Match(question, answer);
    since = now;
    until = now + (pose == Calm ? 1720 : 3080);
  }

  internal void Hear(bool value, long now)
  {
    if (hearing == value)
      return;
    hearing = value;
    if (value)
    {
      since = now;
      until = -1;
    }
  }

  internal void Cue(byte[] wave, long now)
  {
    pcm = wave == null ? null : new VoiceEnvelope(wave, now);
  }

  internal ExpressionFrame At(long now)
  {
    var speech = pcm;
    bool voicing = speech != null && now >= speech.start && now < speech.start + speech.duration;
    if (!voicing && !hearing && now >= until)
      return new ExpressionFrame();
    return new ExpressionFrame
    {
      pose = hearing && !voicing ? Listen : pose,
      hearing = hearing && !voicing,
      voice = voicing,
      open = voicing ? speech.At(now) : 0,
      elapsed = Math.Max(0, now - since)
    };
  }
}

internal sealed partial class ChatWindow
{
  internal readonly Performance actor = new Performance();
  readonly System.Windows.Forms.Timer portraitTimer = new System.Windows.Forms.Timer
  {
    Interval = 50
  };
  int portraitKey = -1, portraitPose = -1;
  Bitmap faceBase;
  Skin actorSkin;
  string reactionText = "";
  void InstallPerformance(Skin skin)
  {
    actorSkin = skin;
    speaker.pulse = actor.Cue;
    portraitTimer.Tick += delegate
    {
      UpdatePortrait();
    };
    Shown += delegate
    {
      portraitTimer.Start();
    };
  }

  void UpdatePortrait()
  {
    if (ended || IsDisposed || WindowState == FormWindowState.Minimized)
      return;
    var f = actor.At(Companion.time.ElapsedMilliseconds);
    if (f.Key == portraitKey)
      return;
    portraitKey = f.Key;
    int n = f.pose == 0 ? 64 : f.pose;
    if (portraitPose != n || faceBase == null)
    {
      if (faceBase != null)
        faceBase.Dispose();
      faceBase = actorSkin.Render(n, new Size(134, 145));
      portraitPose = n;
    }

    var prior = avatar.Image;
    avatar.Image = f.pose == 0 ? (Bitmap)faceBase.Clone() : Skin.Animate(faceBase, f);
    if (prior != null)
      prior.Dispose();
  }

  void StopPerformance()
  {
    portraitTimer.Dispose();
    if (faceBase != null)
      faceBase.Dispose();
    faceBase = null;
    actor.Cue(null, 0);
    actor.Hear(false, 0);
  }
}

sealed partial class Gaze
{
  ExpressionFrame performance;
  int playedMotion;
  ExpressionFrame CurrentFace(long now)
  {
    if (!ChatOpen)
      return new ExpressionFrame();
    return chatWindow.actor.At(now);
  }
}
