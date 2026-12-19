using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Character
{
  internal static readonly string[] personalities =
  {
    "软萌",
    "傲娇",
    "温柔",
    "调皮"
  };
  internal static readonly string[] tones =
  {
    "说话轻快软萌，偶尔提到自己的翅膀或小尾巴。",
    "有一点傲娇，嘴硬心软，用细小的行动表达关心，不讽刺用户。",
    "温柔稳重，耐心听，先接住对方的情绪，少用语气词。",
    "俏皮好奇，偶尔开一个善意的小玩笑，烦恼时认真倾听。"
  };
  internal int Nature
  {
    get
    {
      return save.Num("nature", 0, 0, 3);
    }
  }

  internal string StyleText
  {
    get
    {
      return tones[Nature] + (Rank >= 3 ? "像熟悉的老朋友一样说话，不编造往事。" : Rank > 0 ? "像日渐熟悉的朋友一样说话。" : "刚认识，友善又有分寸。");
    }
  }

  internal void SetNature(int i)
  {
    if (i < 0 || i >= 4)
      return;
    save.Set("nature", i);
    save.Flush(true);
  }

  internal string Familiar(string[] fresh, string[] close)
  {
    return (Rank >= 2 ? close : fresh)[Nature];
  }

  internal string Welcome
  {
    get
    {
      string who = Call == "你" ? "" : Call + "，";
      if (feeling == Feeling.Sulking)
        return who + new[]
        {
          "让我先藏好尾巴。",
          "才没有生气呢，先别碰尾巴。",
          "等我缓一缓，再陪你说话。",
          "小尾巴今天申请休假！"
        }[Nature];
      if (feeling == Feeling.Sleepy)
        return who + new[]
        {
          "还没休息呀？我在呢。",
          "我才没打瞌睡，听着呢。",
          "夜深了，想聊一会儿吗？",
          "被你发现我在打哈欠了。"
        }[Nature];
      if (feeling == Feeling.Proud)
        return who + new[]
        {
          "刚才那一下很厉害吧！",
          "哼，这点魔法还难不倒我。",
          "刚才配合得很好呢。",
          "要给小龙发一枚勋章吗？"
        }[Nature];
      if (Rank == 5)
        return who + new[]
        {
          "老朋友，今天也给你留了个抱抱。",
          "我就知道你会来，旁边的位置一直留着。",
          "又见面了。今天想说什么，我都在。",
          "你来啦！老搭档，今天想玩点什么？"
        }[Nature];
      return who + Familiar(new[] { "小白在这儿。想聊什么？", "找我呀？那我就听一会儿。", "你好，慢慢说，我在听。", "叮，小白龙报到！今天有什么新鲜事？" }, new[] { "你来啦，小尾巴已经摇起来了。", "刚好给你留了空，今天顺利吗？", "又见面了。今天过得怎么样？", "猜猜谁刚才在等你？尾巴先露馅啦。" });
    }
  }

  internal string Comfort
  {
    get
    {
      return Familiar(new[] { "翅膀张开啦，给你留了个刚刚好的位置。", "就抱一下哦。我把翅膀收好。", "来，靠一会儿，什么都不用说。", "收到一份抱抱，回赠双倍！" }, new[] { "还是你喜欢的位置，靠过来吧。", "好啦，今天想抱多久都行。", "我在这里。累了就安心靠着我。", "这次我把尾巴也绕过来，暖和一点。" });
    }
  }

  internal string Cheer
  {
    get
    {
      return Familiar(new[] { "我喜欢你愿意继续试的样子。一点点往前走，也很了不起。", "都坚持到这儿了，当然值得夸。", "你在认真做这件事，我觉得这就值得肯定。", "给今天努力的你盖一枚小龙爪印！" }, new[] { "慢慢来呀，我会一直给你加油。", "我一直都相信你，这可不是临时想的。", "一步一步来，今天也给自己一点肯定。", "老搭档，今天的勇气勋章归你啦！" });
    }
  }

  internal static int Band(int hour)
  {
    return hour < 6 ? 0 : hour < 12 ? 1 : hour < 18 ? 2 : hour < 23 ? 3 : 0;
  }

  internal static readonly string[] bands =
  {
    "深夜",
    "上午",
    "下午",
    "晚上"
  };
  // One mark per day/band, only for an explicit interaction with the pet.
  // No keystrokes, process names, chat text, or per-interaction timestamps.
  internal void Together(DateTime stamp)
  {
    if (!save.Yes("learnBands"))
      return;
    int i = Band(stamp.Hour);
    string stampKey = "seenBand." + i, date = stamp.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    if (save.Get(stampKey) == date)
      return;
    save.Set(stampKey, date);
    save.Set("band." + i, Math.Min(99999, 1 + save.Num("band." + i)));
  }

  internal void ForgetBands()
  {
    for (int i = 0; i < 4; i++)
    {
      save.Set("band." + i, 0);
      save.Set("seenBand." + i, "");
    }

    save.Flush(true);
  }

  internal int UsualBand
  {
    get
    {
      if (!save.Yes("learnBands"))
        return -1;
      int best = -1, high = 2;
      for (int k = 0; k < 4; k++)
      {
        int v = save.Num("band." + k);
        if (v > high)
        {
          high = v;
          best = k;
        }
        else if (v == high)
          best = -1;
      }

      return best;
    }
  }

  internal string Rhythm
  {
    get
    {
      int band = UsualBand;
      return band < 0 ? (save.Yes("learnBands") ? "再相处几天，我就更了解你的习惯了。" : "没有记录互动时段。") : "我们最常在" + bands[band] + "见面。";
    }
  }

  internal string Routine
  {
    get
    {
      return Rhythm + (Favorite == "还在探索" ? "" : "最常一起玩的是「" + Favorite + "」。");
    }
  }

  internal string Invite
  {
    get
    {
      if (UsualBand == Band(DateTime.Now.Hour))
        return new[]
        {
          "又到我们常见面的时间啦。",
          "果然，这个点你会来。",
          "又见面了，休息一小会儿吗？",
          "小尾巴猜对时间啦！"
        }[Nature];
      if (Rank >= 2 && Favorite != "还在探索" && rng.Next(2) == 0)
        return "想再玩一次「" + Favorite + "」吗？";
      return (Rank >= 2 && Call != "你" ? Call + "，" : "") + new[]
      {
        "可以摸摸我的头吗？",
        "刚好有空，陪你玩会儿？",
        "想不想歇一会儿？",
        "猜猜我的尾巴藏哪儿了？"
      }[Nature];
    }
  }
}

internal sealed class HeartNote
{
  internal DateTime date;
  internal string topic = "", text = "";
  internal string Saved
  {
    get
    {
      return topic == "" ? text : "约定 · " + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " · " + topic + (text == "" ? "" : " ｜ " + text);
    }
  }

  internal string Question
  {
    get
    {
      return topic == "" ? "记下「" + LocalBrain.Clean(text, 12) + (text.Length > 12 ? "…" : "") + "」？" : date.ToString("M 月 d 日") + "的" + topic + "，到时问候你？";
    }
  }

  internal string LocalReply(Character c)
  {
    if (topic == "")
      return null;
    string day = date.ToString("M 月 d 日");
    return new[]
    {
      day + "要" + topic + "呀，给你一小团好运。",
      day + "的" + topic + "，别光顾着紧张。我给你加油。",
      "希望你" + day + "的" + topic + "顺利。想聊聊准备得怎么样了吗？",
      day + "的" + topic + "，我先给你攒一颗幸运星。"
    }[c.Nature];
  }

  static readonly Regex topics = new Regex(@"面试|考试|答辩|比赛|演讲|汇报|复试|笔试|入职|开学|出差|搬家|旅行|旅游|毕业|演出|约会|见客户|开会|出发|复诊|体检|手术|看医生|过生日|交稿|上线|发布会|考驾照");
  static readonly Regex dayWords = new Regex(@"大后天|后天|明天|明早|明晚|明儿|(?:下周|下星期|这周|本周|周|星期)[一二三四五六日天]|(?:(?:20\d\d)[年/-])?\d{1,2}[月/-]\d{1,2}[日号]?");
  static bool ParseDay(string word, DateTime today, out DateTime date)
  {
    date = today.Date;
    int days = word == "大后天" ? 3 : word == "后天" ? 2 : word.StartsWith("明") ? 1 : 0;
    if (days > 0)
    {
      date = date.AddDays(days);
      return true;
    }

    int weekIndex = "一二三四五六日天".IndexOf(word[word.Length - 1]);
    if (weekIndex >= 0 && (word.Contains("周") || word.Contains("星期")))
    {
      int target = Math.Min(6, weekIndex), current = ((int)today.DayOfWeek + 6) % 7;
      int delta = target - current;
      if (word.StartsWith("下"))
        delta += 7;
      else if (delta < 0 && !word.StartsWith("这") && !word.StartsWith("本"))
        delta += 7;
      if (delta <= 0)
        return false;
      date = date.AddDays(delta);
      return true;
    }

    var nums = Regex.Matches(word, @"\d+");
    if (nums.Count != 2 && nums.Count != 3)
      return false;
    try
    {
      int year = nums.Count == 3 ? Int32.Parse(nums[0].Value) : today.Year;
      int m = Int32.Parse(nums[nums.Count - 2].Value), d = Int32.Parse(nums[nums.Count - 1].Value);
      date = new DateTime(year, m, d);
      if (nums.Count == 2 && date < today.Date)
        date = new DateTime(year + 1, m, d);
      return date > today.Date && (date - today.Date).TotalDays <= 367;
    }
    catch (ArgumentOutOfRangeException)
    {
      return false;
    }
  }

  internal static HeartNote Detect(string raw, DateTime today)
  {
    var s = (raw ?? "").Trim().TrimEnd('。', '！', '!', '~', '～');
    if (s.Length < 3 || s.Length > 96 || Regex.IsMatch(s, @"[?？\r\n]|取消|不去|不想|没有|不用|并非|不是|不知道|假如|如果|不一定|可能|比如|听说|改期|推迟|不再|不需要|我朋友|同事|同学|忘掉|记住|记忆|^你|怎么办|帮我|教我|请问|密码|证件|验证码|密钥|手机号|身份证|\d{7,}|https?://"))
      return null;
    DateTime when;
    var t = topics.Match(s);
    var d = dayWords.Match(s);
    if (t.Success && d.Success && s.Length <= 54 && dayWords.Matches(s).Count == 1 && topics.Matches(s).Count == 1 && Regex.IsMatch(s, @"^(?:小白[，, ]*)?(?:我|大?后天|明[天早晚儿]|下周|下星期|这周|本周|周|星期|\d)") && !Regex.IsMatch(s, "想问|写一|帮忙|准备什么|怎么|怎样|建议|推荐|要不要|能不能|需要做|可以吗|吗$|她|他") && ParseDay(d.Value, today, out when))
      return new HeartNote
      {
        date = when,
        topic = t.Value,
        text = s
      };
    if (s.Length <= 44 && Regex.IsMatch(s, @"^我(?:平时|最|特别|比较|很|一直|不|尤其|更|非常|有点)?(?:喜欢|爱吃|爱喝|讨厌|害怕|偏爱|爱好是|习惯|养了|的生日是|对.+过敏).+") && !Regex.IsMatch(s, "什么|为什么|吗|嘛|怎么样|哪|猜|可是|但是|觉得|今天|明天|昨天|你$"))
      return new HeartNote
      {
        text = s
      };
    return null;
  }

  internal static bool Parse(string raw, out DateTime day, out string tag)
  {
    var m = Regex.Match(raw, @"^(?:约定|已问候) · (\d{4}-\d{2}-\d{2}) · ([^\s｜]{1,10})(?: ｜ .*)?$");
    day = DateTime.MinValue;
    tag = m.Groups[2].Value;
    return m.Success && topics.Match(tag).Value == tag && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
  }

  internal bool Exists(Memories db)
  {
    if (db.notes.Contains(Saved))
      return true;
    if (topic != "")
      foreach (string item in db.notes)
      {
        DateTime when;
        string what;
        if (Parse(item, out when, out what) && when == date && what == topic)
          return true;
      }

    return false;
  }

  internal static int Due(Memories db, DateTime now)
  {
    if (db == null || db.unavailable)
      return -1;
    for (int i = 0; i < db.notes.Count; i++)
    {
      string item = db.notes[i];
      DateTime date;
      string what;
      if (!item.StartsWith("约定 · ") || !Parse(item, out date, out what))
        continue;
      int offset = (now.Date - date).Days;
      if (offset >= 0 && offset <= 2)
        return i;
    }

    return -1;
  }

  internal static string Visit(Memories db, DateTime now, Character c)
  {
    if (!c.save.Yes("checkIn"))
      return "";
    int i = Due(db, now);
    if (i < 0)
      return "";
    string source = db.notes[i], what;
    DateTime date;
    if (!Parse(source, out date, out what))
      return "";
    string when = now.Date == date ? "今天" : (now.Date - date).Days == 1 ? "昨天" : "前天";
    if (!db.ReplaceNote(i, "已问候" + source.Substring(2)))
      return "";
    string who = c.Rank >= 2 && c.Call != "你" ? c.Call + "，" : "";
    if (now.Date == date && now.Hour < 15)
      return who + new[]
      {
        "记得你今天有" + what + "，小白给你加油！",
        "今天的" + what + "，我可没忘。祝你顺利。",
        "今天要" + what + "，愿你一切顺利。需要我陪你准备吗？",
        "今天的" + what + "，送你一颗小龙幸运星。"
      }[c.Nature];
    return who + when + "的" + what + new[]
    {
      "怎么样呀？想听你说说。",
      "还顺利吗？我可一直记着呢。",
      "还好吗？想说的话，我在听。",
      "怎么样？我把耳朵竖起来啦。"
    }[c.Nature];
  }
}
