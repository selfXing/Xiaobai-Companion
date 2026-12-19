using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class Gaze
{
  void SetupNest()
  {
    bed = new MoonHome(profile, nestArt, BedTouch);
    card.nestArt = nestArt;
    card.openNest = () => NestPanel(false);
    card.manageNest = HandleHome;
    card.openNature = delegate
    {
      card.NaturePage();
    };
    card.wearItem = Decorate;
    var home = new ToolStripMenuItem("月光小窝");
    menu.Items.Insert(2, home);
    home.DropDownItems.Add("小窝与装扮", null, delegate
    {
      NestPanel(false);
    });
    var show = home.DropDownItems.Add("收起小窝", null, delegate
    {
      HandleHome(0);
    });
    var sleep = home.DropDownItems.Add("回窝打盹", null, delegate
    {
      HandleHome(1);
    });
    home.DropDownItems.Add("把窝放到身边", null, delegate
    {
      HandleHome(5);
    });
    home.DropDownItems.Add("飞到窗沿", null, delegate
    {
      HandleHome(4);
    });
    menu.Opening += delegate
    {
      home.Enabled = !paused && Companion.target != null;
      show.Text = profile.Yes("nest") ? "收起小窝" : "摆出小窝";
      sleep.Text = trip.Active ? "叫小白回来" : "回窝打盹";
    };
  }

  void NestPanel(bool nearBed)
  {
    var t = Companion.target;
    if (t == null || paused || t.editing)
      return;
    card.atHome = nearBed && bed.Visible;
    card.homeAnchor = bed.scene;
    card.Attach(t);
    card.NestPage(trip.Active);
  }

  void Toggle(string key)
  {
    profile.Set(key, !profile.Yes(key));
    profile.Flush(true);
  }

  void HandleHome(int k)
  {
    var t = Companion.target;
    if (t == null || paused || t.editing)
      return;
    long now = Companion.time.ElapsedMilliseconds;
    switch (k)
    {
      case 0:
        Toggle("nest");
        if (!profile.Yes("nest"))
        {
          CloseBed();
          lastAttention = now;
          card.atHome = false;
        }
        else
          PlaceBed(t, now);
        if (card.Visible)
          NestPanel(card.atHome);
        break;
      case 1:
        if (trip.Active)
          WakeGuest(t, now);
        else
          RequestVisit(VisitPlace.Nap, false);
        break;
      case 2:
        RequestVisit(VisitPlace.Crystal, false);
        break;
      case 3:
        card.Storefront();
        break;
      case 4:
        RequestVisit(VisitPlace.Ledge, false);
        break;
      case 5:
        profile.Set("nest", true);
        PlaceBed(t, now, true);
        profile.Flush(true);
        card.CloseCard();
        break;
      case 6:
        Toggle("autoNest");
        if (trip.voluntary && trip.place != VisitPlace.Ledge && !profile.Yes("autoNest"))
          trip.Return(t, now);
        NestPanel(card.atHome);
        break;
      case 7:
        Toggle("ledge");
        if (trip.voluntary && trip.place == VisitPlace.Ledge && !profile.Yes("ledge"))
          trip.Return(t, now);
        NestPanel(card.atHome);
        break;
      case 8:
        card.NaturePage();
        break;
      case 9:
        card.atHome = false;
        card.Attach(t);
        card.Home();
        break;
    }
  }

  void Decorate(int i, bool purchase)
  {
    if (i < 0 || i >= 4)
      return;
    if (purchase)
    {
      if (dragon.book.Own(i))
      {
        card.Storefront();
        return;
      }

      if (!dragon.book.Buy(i))
      {
        card.PurchaseFailed(i);
        return;
      }

      profile.Set("showItem." + i, true);
    }
    else
    {
      if (!dragon.book.Own(i))
        return;
      Toggle("showItem." + i);
    }

    if (profile.Yes("showItem." + i))
      profile.Set("nest", true);
    profile.Flush(true);
    PlaceBed(Companion.target, Companion.time.ElapsedMilliseconds);
    card.Storefront();
  }
}

sealed partial class PlayCard
{
  internal Action openNest, openNature;
  internal Action<int> manageNest;
  internal Action<int, bool> wearItem;
  internal NestArt nestArt;
  internal bool atHome;
  internal Rectangle homeAnchor;
  int showArt = -1;
  static string On(bool enabled)
  {
    return enabled ? "开" : "关";
  }

  internal void NestPage(bool visiting)
  {
    var p = life.save;
    Present("月光小窝   ·   " + life.magic.mana + " 魔力", "拖动摆放，点小窝睡觉或起床。", new[] { p.Yes("nest") ? "收起小窝" : "摆出小窝", visiting ? "叫小白回来" : "回窝打盹", "研究水晶球", "装扮小店", "飞到窗沿", "把窝放到身边", "自动回窝 · " + On(p.Yes("autoNest")), "坐窗沿 · " + On(p.Yes("ledge")), "陪伴设置", "返回互动" }, 2, manageNest, 60000, false, "小白   ·   桌面小窝");
    buttons[0].tone = 0;
    buttons[1].tone = 1;
    buttons[3].tone = 1;
    Invalidate();
  }

  internal void NoLedge()
  {
    Present("这里坐不下呢", "把普通窗口往下挪一点，留出一只小白的高度。", new[] { "再试一次", "回小窝菜单" }, 2, delegate (int i)
    {
      if (i == 0)
        manageNest(4);
      else
        openNest();
    }, 14000);
  }

  internal void Storefront()
  {
    var options = new string[6];
    var p = life.save;
    for (int i = 0; i < 4; i++)
    {
      var name = NestArt.items[i];
      options[i] = name + "   " + (life.magic.Own(i) ? (p.Yes("showItem." + i) ? "收起" : "摆上") : NestArt.prices[i] + " 魔力");
    }

    options[4] = "回小窝菜单";
    options[5] = "完成";
    Present("装扮小店   ·   " + life.magic.mana + " 魔力", "点选可预览，兑换后随时摆放。", options, 2, delegate (int k)
    {
      if (k == 5)
      {
        CloseCard();
        return;
      }

      if (k == 4)
      {
        openNest();
        return;
      }

      if (life.magic.Own(k))
        wearItem(k, false);
      else
        ConfirmPurchase(k);
    }, 60000, false, "小白   ·   只用游戏内魔力");
    buttons[0].tone = 0;
    for (int i = 0; i < 4; i++)
      if (life.magic.Own(i) && p.Yes("showItem." + i))
        buttons[i].tone = 1;
    Invalidate();
  }

  void ConfirmPurchase(int k)
  {
    int price = NestArt.prices[k], remaining = life.magic.mana - price;
    if (remaining < 0)
    {
      PurchaseFailed(k);
      return;
    }

    Present(NestArt.items[k] + "   ·   " + price + " 魔力", "兑换后剩余 " + remaining + " 魔力。只需兑换一次。", new[] { "确认兑换", "返回小店" }, 2, delegate (int i)
    {
      if (i == 0)
        wearItem(k, true);
      else
        Storefront();
    }, 45000, false, "小白   ·   摆件预览");
    showArt = k;
    for (int i = 0; i < 2; i++)
    {
      var b = buttons[i];
      b.box.Offset(0, 118);
    }

    height += 118;
    Position();
    Invalidate();
  }

  internal void PurchaseFailed(int i)
  {
    int diff = NestArt.prices[i] - life.magic.mana;
    Present(diff > 0 ? "还差 " + diff + " 魔力" : "这次没有兑换", "魔力没有扣除。" + (diff > 0 ? "摸摸小白，或者一起玩游戏吧。" : "请检查本机存储是否可写。"), new[] { "回到小店", "完成" }, 2, delegate (int k)
    {
      if (k == 0)
        Storefront();
      else
        CloseCard();
    });
  }

  internal void NaturePage()
  {
    var p = life.save;
    var labels = new string[10];
    for (int i = 0; i < 4; i++)
      labels[i] = Character.personalities[i] + (life.Nature == i ? "  ·  当前" : "");
    labels[4] = "记忆建议 · " + On(p.Yes("askNotes"));
    labels[5] = "约定问候 · " + On(p.Yes("checkIn"));
    labels[6] = "互动时段 · " + On(p.Yes("learnBands"));
    labels[7] = "聊聊天";
    labels[8] = "月光小窝";
    labels[9] = "返回互动";
    Present(life.RankName + "   ·   " + Character.personalities[life.Nature], life.Rhythm, labels, 2, delegate (int k)
    {
      if (k < 4)
      {
        life.SetNature(k);
        NaturePage();
      }
      else if (k < 7)
      {
        string key = new[]
        {
          "askNotes",
          "checkIn",
          "learnBands"
        }[k - 4];
        p.Set(key, !p.Yes(key));
        p.Flush(true);
        NaturePage();
      }
      else if (k == 7)
        openChat();
      else if (k == 8)
        openNest();
      else
      {
        atHome = false;
        Home();
      }
    }, 50000, false, "小白   ·   性格与陪伴");
    buttons[0].tone = 0;
    buttons[life.Nature].tone = 1;
    Invalidate();
  }
}
