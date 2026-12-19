using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Dialogue
{
  internal readonly Character friend;
  internal readonly LocalBrain model;
  internal readonly Memories memory;
  internal readonly List<string> recent = new List<string>();
  readonly Func<Spell, bool> cast;
  internal Dialogue(Character life, Memories notes, LocalBrain brain, Func<Spell, bool> start)
  {
    friend = life;
    model = brain;
    memory = notes;
    cast = start;
  }

  internal string Prompt(string q)
  {
    string known = memory.Related(q);
    string system = "你是一位中文聊天助手，名字叫小白。用简短的中文回答，每次不超过三句话。" + friend.StyleText;
    if (q.Contains("小白") || q.Contains("龙") || q.Contains("翅膀") || q.Contains("尾巴") || q.Contains("你的样子"))
      system += "你是一只住在用户桌面上的白色小龙，紫色眼睛，有带鳞片的小尾巴，会喷紫色火焰。你现在很" + friend.Mood + "。";
    if (friend.Call != "你" && (q.Contains("叫我") || q.Contains("称呼")))
      system += "你称呼对方为「" + friend.Call + "」。";
    if (known != "")
      system += "仅供参考的用户资料「" + known + "」。";
    return LocalBrain.Format(system, recent, q);
  }

  internal void Include(string q, string answer)
  {
    recent.Add(LocalBrain.Clean(q, 280));
    recent.Add(LocalBrain.Clean(answer, 224));
    while (recent.Count > 6)
      recent.RemoveRange(0, 2);
  }

  internal string RecallAll()
  {
    if (memory.unavailable)
      return "我打不开这份记忆。请使用保存它的 Windows 账户。";
    if (memory.notes.Count == 0)
      return "还没有长久记忆。你可以说“记住我喜欢紫色”。";
    var str = new StringBuilder("你让我记住了这些。");
    for (int i = 0; i < memory.notes.Count; i++)
      str.Append("\n").Append(i + 1).Append("  ").Append(memory.notes[i]);
    return str.ToString();
  }

  string KnownFact(string q)
  {
    // Quoted, user-saved facts take priority over a small model's guesses.
    if (!Regex.IsMatch(q, @"(?:我|咱)(?:最|以前|平时|一般|比较|通常|不|很|曾经|曾|平常|都|爱|更|有点|的)*?(?:喜欢|爱好|爱吃|爱喝|偏好|爱玩|讨厌|害怕|养了|家住|住在|住哪|在哪|生日|宠物|猫|狗|工作是|职业|梦想|兴趣|说过|让你记|告诉过你|最爱|最怕|想要)") || !Regex.IsMatch(q, @"(?:什么|哪里|哪儿|哪|谁|多少|几|吗|来着|记得|记不记得|何时|啥|怎么)") || q.Contains("最喜欢的技能"))
      return null;
    if (memory.unavailable)
      return "我现在读不到记忆，暂时没法核对。";
    int score = 0;
    string best = "";
    Func<string, string> simple = s => s.Replace("爱吃", "喜欢").Replace("爱喝", "喜欢").Replace("爱玩", "喜欢").Replace("喜欢吃", "喜欢").Replace("最爱", "喜欢").Replace("最怕", "害怕").Replace("偏好", "喜欢").Replace("喜欢喝", "喜欢").Replace("最", "").Replace("我的", "我");
    string pattern = simple(q);
    for (int i = memory.notes.Count - 1; i >= 0; i--)
    {
      string note = simple(memory.notes[i]);
      int points = 0;
      foreach (string key in new[]
      {
        "喜欢",
        "讨厌",
        "害怕",
        "生日",
        "宠物",
        "兴趣",
        "梦想",
        "职业",
        "养了",
        "工作",
        "住",
        "猫",
        "狗",
        "想要",
        "爱好"
      }

      )
        if (note.Contains(key) && pattern.Contains(key))
          points += key.Length + 1;
      for (int j = 0; j + 1 < pattern.Length; j++)
      {
        var part = pattern.Substring(j, 2);
        if (part != "我喜" && part != "喜欢" && part != "我的" && part != "记得" && part != "知道" && part != "什么" && part != "告诉" && part != "诉我" && note.Contains(part))
          points += 2;
      }

      if (points > score)
      {
        score = points;
        best = memory.notes[i];
      }
    }

    if (score >= 2)
      return "我记得你说过「" + best + "」。";
    if (q.Contains("说过什么") || q.Contains("记住什么") || q.Contains("告诉过你什么"))
      return RecallAll();
    return "我还没记下这件事。可以用“记住……”告诉我。";
  }

  internal string Local(string raw)
  {
    string q = raw.Trim().TrimEnd('！', '!', '。', '？', '?', '~', '～').Trim();
    string phrase = q.TrimStart('/').Trim();
    if (phrase.StartsWith("小白，") || phrase.StartsWith("小白,"))
      phrase = phrase.Substring(3).TrimStart();
    if (phrase == "记忆" || phrase == "查看记忆" || phrase == "你记得什么" || phrase == "你还记得什么" || phrase == "你还记得我吗" || phrase == "我的记忆")
      return RecallAll();
    if (phrase == "忘记全部" || phrase == "清空记忆" || phrase == "忘掉所有记忆")
      return "请点窗口上的「记忆」，可以逐条删除或清空。";
    Match remove = Regex.Match(phrase, @"^(?:忘记|忘掉|删除记忆)\s*第?\s*([0-9]{1,2})\s*条?$");
    if (remove.Success)
    {
      int index = Int32.Parse(remove.Groups[1].Value) - 1;
      if (index < 0 || index >= memory.notes.Count)
        return "没有这个编号，点「记忆」就能看清单。";
      if (!memory.Erase(index))
        return "删除没有成功。请检查本地文件是否可写。";
      recent.Clear();
      return "已经忘记这条了。";
    }

    if (phrase == "记住" || phrase == "请记住" || phrase == "帮助" || phrase == "你会什么" || phrase == "怎么玩")
      return "试试说“记住我喜欢葡萄”“叫我小星”“陪伴多久”，也可以直接说“喷火”“分身”“下雪”或“变身预览”。";
    Match note = Regex.Match(phrase, @"^(?:请你|请|帮我)?记住[\s：:，,]*(.+)$", RegexOptions.Singleline);
    if (note.Success && !raw.Trim().EndsWith("?") && !raw.Trim().EndsWith("？") && !phrase.StartsWith("记住了吗") && !phrase.StartsWith("记住了什么"))
    {
      string text = note.Groups[1].Value.Trim();
      if (text.Length > 96)
        return "一条最多能记 96 个字，分成两条告诉我吧。";
      if (memory.unavailable)
        return "我暂时读不到原来的记忆，先保留了原文件。";
      var day = HeartNote.Detect(text, DateTime.Today);
      if (day != null && day.topic != "" && friend.save.Yes("checkIn"))
      {
        if (day.Exists(memory) || memory.Remember(day.Saved))
          return "记住啦。" + day.date.ToString("M 月 d 日") + "我会在聊天里问候你。";
      }
      else if (memory.Remember(text))
        return "记住啦。这条已保存在这台电脑上。";
      return memory.notes.Count >= 20 ? "记忆已经有 20 条了，先删掉不需要的吧。" : "我没能保存这条记忆，请检查本地存储。";
    }

    Match name = Regex.Match(phrase, @"^(?:以后|请|以后请)?叫我[\s：:，,]*(.{1,20})$");
    if (name.Success && !raw.Trim().EndsWith("?") && !raw.Trim().EndsWith("？"))
    {
      string text = Gaze.SafeName(name.Groups[1].Value);
      if (text == "" || text == "什么")
        return "点「称呼与纪念日」就可以改称呼。";
      friend.save.Set("call", text);
      friend.save.Flush(true);
      return "好呀，" + text + "。以后就这么叫你。";
    }

    if (phrase == "我的约定" || phrase == "有什么约定" || phrase == "约定" || phrase == "查看约定")
    {
      var items = memory.notes.FindAll(s => s.StartsWith("约定 · "));
      return items.Count == 0 ? "暂时没有待问候的约定。" : "你记下的约定。\n" + String.Join("\n", items.ToArray());
    }

    if (phrase == "我的习惯" || phrase == "你知道我的习惯吗")
      return friend.Routine;
    if (phrase == "你的性格" || phrase == "你是什么性格")
      return "现在是「" + Character.personalities[friend.Nature] + "」。" + friend.Hello;
    if (phrase == "我是谁" || phrase == "我叫什么" || phrase == "我叫什么名字" || phrase == "你怎么叫我")
      return friend.Call == "你" ? "我还不知道你的名字。可以说“叫我小星”。" : "我叫你" + friend.Call + "。";
    if (phrase == "你是谁" || phrase == "你叫什么" || phrase == "你叫什么名字")
      return "我是小白，你桌面上的小白龙。看见我身后那条带鳞片的小尾巴了吗？";
    if (phrase == "你好" || phrase == "小白" || phrase == "在吗" || phrase == "早上好" || phrase == "嗨")
      return friend.Hello;
    if (phrase == "晚安" || phrase == "睡了")
      return (friend.Call == "你" ? "" : friend.Call + "，") + "晚安。我把小翅膀收好，陪你一起休息。";
    if (phrase == "心情" || phrase == "你还好吗" || phrase == "你现在什么心情")
      return "我现在有点" + friend.Mood + "。" + friend.Hello;
    if (phrase == "魔力" || phrase == "魔力多少" || phrase == "好感" || phrase == "好感度" || phrase == "状态")
      return "我们是「" + friend.RankName + "」。\n" + friend.magic.Meter + "  ·  合拍 " + friend.magic.Stars + "/5";
    if (phrase == "陪伴多久" || phrase == "陪伴记录" || phrase == "陪了我多久")
      return "我已陪你 " + Character.Duration(friend.total) + "，一共见面 " + friend.save.Num("days") + " 天。";
    if (phrase == "最常玩" || phrase == "最喜欢的技能")
      return friend.Favorite == "还在探索" ? "我们再多玩几次就知道啦。" : "最近我们最常玩的是「" + friend.Favorite + "」。";
    if (phrase == "纪念日" || phrase == "我们的纪念日")
      return "我们的纪念日是 " + friend.Anniversary.ToString("M 月 d 日") + "。" + (friend.UntilDay(DateTime.Today) == 0 ? "就是今天！" : "");
    string known = KnownFact(phrase);
    if (known != null)
      return known;
    if (Regex.IsMatch(phrase, "夸夸我|夸我一下|表扬我|鼓励我|给我加油"))
    {
      var who = friend.Call == "你" ? "" : friend.Call + "，";
      if (phrase.Contains("代码") || phrase.Contains("编程"))
        return who + "一行一行写到这里，很不容易呀。今天的这份耐心，值得我为你放一场流星雨。";
      return who + friend.Cheer;
    }

    if (Regex.IsMatch(phrase, "^(抱抱|抱一下|抱抱我|摸摸你|可以抱抱吗|想抱抱)$"))
      return friend.Comfort;
    Spell skill = Spell.None;
    switch (phrase)
    {
      case "喷火":
      case "紫焰龙息":
      case "喷个火":
        skill = Spell.Breath;
        break;
      case "分身":
      case "分身魔法":
        skill = Spell.Twins;
        break;
      case "变身预览":
      case "试试变身":
        skill = Spell.Trial;
        break;
      case "星空":
      case "看星星":
      case "星空降临":
        skill = Spell.Shower;
        break;
      case "下雪":
      case "冰晶龙息":
        skill = Spell.Frost;
        break;
      case "画画":
      case "龙焰绘画":
        skill = Spell.Ink;
        break;
      case "护盾":
      case "龙鳞守护":
        skill = Spell.Guard;
        break;
    }

    if (skill != Spell.None)
    {
      if (cast == null || !cast(skill))
        return "现在有点忙，等我一下再试吧。";
      switch (skill)
      {
        case Spell.Twins:
          return "一、二、三！猜猜哪只才是我？";
        case Spell.Trial:
          return "看这里，我换上长裙啦！";
        case Spell.Ink:
          return "快动动鼠标，我来跟着你画。";
        case Spell.Frost:
          return "伸手，接一片雪花。";
        case Spell.Guard:
          return "轻轻点我一下，看看护盾上的涟漪。";
        case Spell.Shower:
          return "快许个愿，流星来啦。";
        default:
          return "呼——看我的龙息！";
      }
    }

    return null;
  }

  internal string Fallback(string q)
  {
    if (q.Contains("累") || q.Contains("烦") || q.Contains("休息"))
      return "先把肩膀放松，喝口水吧。你歇一会儿，我帮你守着桌面。";
    if (q.Contains("谢谢") || q.Contains("喜欢你"))
      return "嘿嘿，我的小尾巴快藏不住了。";
    if (q.Contains("鼓励") || q.Contains("加油"))
      return "先做眼前最小的一步吧。等你做好，我送你一场星星雨。";
    if (q.Contains("摸摸") || q.Contains("抱抱"))
      return "翅膀借给你靠一会儿。";
    return "我还在呢。简单模式下可以问我心情、魔力，或让我放个魔法。";
  }
}
