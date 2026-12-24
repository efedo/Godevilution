using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** TalkID from game/stores/stores.hpp. */
internal enum NativeTalk : byte
{
    None, Smith, SmithBuy, SmithSell, SmithRepair, Witch, WitchBuy, WitchSell, WitchRecharge, WitchRefillMana,
    NoMoney, NoRoom, Confirm, Boy, BoyBuy, Healer, Storyteller, HealerBuy, StorytellerIdentify, SmithPremiumBuy,
    Gossip, StorytellerIdentifyShow, Tavern, Drunk, Barmaid,
}

internal enum NativeStoreLineType : byte { Label, Divider, Selectable }

/** STextStruct: one row of the store text grid. */
internal struct NativeStoreLine
{
    internal string Text;
    internal int Value;
    internal NativeUiFlags Flags;
    internal NativeStoreLineType Type;
    internal int X;
    internal int YOffset;

    internal readonly bool IsDivider => Type == NativeStoreLineType.Divider;
    internal readonly bool IsSelectable => Type == NativeStoreLineType.Selectable;
    internal readonly bool HasText => !string.IsNullOrEmpty(Text);
}

/** An item row: its price, the store slot to buy it from or the player item a service acts on. */
/** OfferId is the vendor offer seen when the row was built; a purchase sends it so the host refuses a changed offer. */
internal sealed record NativeStoreItem(ItemStateSnapshot State, uint Price, uint? StoreSlot = null, PlayerItemReference? Item = null,
    string? OfferId = null);

/** What the vendor offers and what the player carries, as the host reports it. */
internal sealed class NativeStoreData
{
    internal int Towner { get; init; } = -1;
    internal uint StoreId { get; init; }
    /** The host has opened StoreId and sent its stock. */
    internal bool StoreReady { get; init; }
    /** TotalPlayerGold: carried gold plus the stash gold. */
    internal long Gold { get; init; }
    internal int RoomForGold { get; init; }
    internal IReadOnlyList<NativeStoreItem> Vendor { get; init; } = [];
    /** Griswold's premium items; empty when the host has none. */
    internal IReadOnlyList<NativeStoreItem> Premium { get; init; } = [];
    internal NativeStoreItem? Boy { get; init; }
    /** Wirt has an item the host shows only after the 50-gold look is paid. */
    internal bool BoyWithheld { get; init; }
    internal bool BoyHasItem => Boy is not null || BoyWithheld;
    internal IReadOnlyList<NativeStoreItem> Sell { get; init; } = [];
    internal IReadOnlyList<NativeStoreItem> Repair { get; init; } = [];
    internal IReadOnlyList<NativeStoreItem> Recharge { get; init; } = [];
    internal IReadOnlyList<NativeStoreItem> Identify { get; init; } = [];
    /** The towner's quest topics, in Quests order, without the gossip line. */
    internal IReadOnlyList<NativeTownSpeech> QuestTopics { get; init; } = [];
    internal IReadOnlyList<string> QuestTopicTitles { get; init; } = [];
    internal NativeTownSpeech? Gossip { get; init; }
    /** StoreAutoPlace(item, persistItem: false). */
    internal Func<ItemStateSnapshot, bool> CanPlace { get; init; } = _ => true;
}

internal enum NativeStoreEffectKind { OpenStore, Purchase, PurchasePremium, ViewBoyItem, Sell, Repair, Recharge, Identify, RefillMana, OpenStash, Speech, Close }

/** A host command or presentation change requested by StoreEnter or StoreESC. */
internal readonly record struct NativeStoreEffect(NativeStoreEffectKind Kind, NativeStoreItem? Item = null,
    NativeTownSpeech? Speech = null, NativeTalk Then = NativeTalk.None);

/**
 * StoreManager from game/stores/stores.cpp as the server-backed client runs it: the 104-line text grid, the
 * StartStore pages, StoreUp/Down/Prior/Next, StoreEnter, StoreESC and CheckStoreBtn. Host commands come back as
 * effects. English uses the 12 pixel line height (IsSmallFontTall is false).
 */
internal sealed class NativeStoreText
{
    internal const int NumStoreLines = 104, PaddingTop = 32, SmallLineHeight = 12, TextHeight = 12, BackButtonLine = 22;
    internal const int MaxSellItems = 48;
    /** BoyEnter: what Wirt charges to show his item. */
    internal const uint BoyViewFee = 50;
    internal static readonly string[] TownerNames = ["Griswold", "Pepin", "", "Ogden", "Cain", "Farnham", "Adria", "Gillian", "Wirt"];

    private readonly NativeStoreLine[] lines = new NativeStoreLine[NumStoreLines];
    private NativeStoreData data = new();
    private NativeStoreItem? tempItem;
    private int townerId;

    internal NativeTalk Active { get; private set; }
    internal NativeTalk OldActive { get; private set; }
    internal int CurrentLine { get; set; } = -1;
    internal int OldLine { get; private set; }
    internal int ScrollPos { get; private set; }
    internal int OldScrollPos { get; private set; }
    internal int NextScrollPos { get; private set; }
    internal int PreviousScrollPos { get; private set; } = 5;
    internal int NumTextLines { get; private set; }
    internal int CurrentItemIndex { get; private set; }
    internal bool IsTextFullSize { get; private set; }
    internal bool HasScrollbar { get; private set; }
    internal bool RenderGold { get; private set; }
    internal long Gold => data.Gold;
    internal bool IsOpen => Active != NativeTalk.None;
    internal IReadOnlyList<NativeStoreLine> Lines => lines;
    internal NativeStoreItem? TempItem => tempItem;

    internal void SetData(NativeStoreData value) => data = value;

    /** OpenStore for a towner: the TalkID its towners.cpp talk handler starts. */
    internal static NativeTalk ForTowner(int towner) => towner switch {
        0 => NativeTalk.Smith,
        1 => NativeTalk.Healer,
        3 => NativeTalk.Tavern,
        4 => NativeTalk.Storyteller,
        5 => NativeTalk.Drunk,
        6 => NativeTalk.Witch,
        7 => NativeTalk.Barmaid,
        8 => NativeTalk.Boy,
        _ => NativeTalk.None,
    };

    internal void Open(int towner, NativeStoreData value)
    {
        townerId = towner;
        data = value;
        BoyLookPending = false;
        StartStore(ForTowner(towner));
    }

    internal void Close()
    {
        BoyLookPending = false;
        Active = NativeTalk.None;
        ClearSText(0, NumStoreLines);
    }

    /** DrawSText's per-frame ScrollXxx, run whenever the host data changes. */
    internal void Refresh(NativeStoreData value)
    {
        data = value;
        RefreshRows();
        scrolled = (Active, ScrollPos, data);
    }

    private void RefreshRows()
    {
        if (!HasScrollbar) return;
        switch (Active) {
        case NativeTalk.SmithBuy:
        case NativeTalk.WitchBuy:
        case NativeTalk.HealerBuy:
        case NativeTalk.SmithPremiumBuy:
            var offers = VendorItems(Active);
            if (offers.Count == 0) {
                StoreESC();
                return;
            }
            NumTextLines = Math.Max(offers.Count - 4, 0);
            ScrollPos = Math.Min(ScrollPos, NumTextLines);
            ScrollVendorStore(offers, offers.Count, ScrollPos);
            break;
        case NativeTalk.SmithSell:
        case NativeTalk.SmithRepair:
        case NativeTalk.WitchSell:
        case NativeTalk.WitchRecharge:
        case NativeTalk.StorytellerIdentify:
            var items = PlayerItems(Active);
            if (items.Count == 0) {
                StartStore(Active);
                return;
            }
            CurrentItemIndex = items.Count;
            ScrollPos = Math.Min(ScrollPos, Math.Max(items.Count - 4, 0));
            ScrollVendorStore(items, items.Count, ScrollPos, selling: false);
            break;
        }
    }

    private (NativeTalk Active, int ScrollPos, NativeStoreData Data)? scrolled;

    /**
     * DrawSText re-runs the scroll list every frame, so rows follow ScrollPos. Here the rows are rebuilt only when
     * the page, the scroll position or the data changed since the last build; true when they were.
     */
    internal bool Rescroll()
    {
        if (scrolled == (Active, ScrollPos, data)) return false;
        Refresh(data);
        return true;
    }

    private IReadOnlyList<NativeStoreItem> PlayerItems(NativeTalk talk) => talk switch {
        NativeTalk.SmithSell or NativeTalk.WitchSell => data.Sell,
        NativeTalk.SmithRepair => data.Repair,
        NativeTalk.WitchRecharge => data.Recharge,
        NativeTalk.StorytellerIdentify => data.Identify,
        _ => [],
    };

    private void AddSLine(int y)
    {
        lines[y].X = 0;
        lines[y].YOffset = 0;
        lines[y].Text = "";
        lines[y].Type = NativeStoreLineType.Divider;
    }

    private void AddSTextVal(int y, int value) => lines[y].Value = value;

    private void AddSText(int x, int y, string text, NativeUiFlags flags, bool selectable)
    {
        lines[y].X = x;
        lines[y].YOffset = 0;
        lines[y].Text = text;
        lines[y].Flags = flags;
        lines[y].Type = selectable ? NativeStoreLineType.Selectable : NativeStoreLineType.Label;
    }

    private void AddOptionsBackButton()
    {
        AddSText(0, BackButtonLine, "Back", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        lines[BackButtonLine].YOffset = 6;
    }

    private void AddItemListBackButton(bool selectable = false)
    {
        AddSLine(BackButtonLine - 1);
        AddSText(0, BackButtonLine, "Back", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, selectable);
        lines[BackButtonLine].YOffset = 6;
    }

    internal void ClearSText(int start, int end)
    {
        for (var i = start; i < end; i++)
            lines[i] = new NativeStoreLine { Text = "" };
    }

    /** PrintStoreItem: the power line, then the damage or armor, durability and requirement line. */
    internal static List<string> ItemLines(ItemStateSnapshot item)
    {
        var result = new List<string>();
        var product = "";
        if (item.Identified) {
            if (item.Magical != NativeInfoBox.QualityUnique && item.PrefixPower != -1)
                product += NativeInfoBox.Power(item.PrefixPower, item);
            if (item.SuffixPower != -1) {
                if (product.Length != 0) product += ",  ";
                product += NativeInfoBox.Power(item.SuffixPower, item);
            }
        }
        if (item.MiscId == NativeInfoBox.MiscStaff && item.MaxCharges != 0) {
            if (product.Length != 0) product += ",  ";
            product += $"Charges: {item.Charges}/{item.MaxCharges}";
        }
        if (product.Length != 0) {
            result.Add(product);
            product = "";
        }
        if (item.ItemType != NativeInfoBox.MiscType) {
            if (item.ItemClass == NativeInfoBox.ClassWeapon) product = $"Damage: {item.MinDamage}-{item.MaxDamage}  ";
            else if (item.ItemClass == NativeInfoBox.ClassArmor) product = $"Armor: {item.ArmorClass}  ";
            if (item.MaxDurability != NativeInfoBox.DurIndestructible && item.MaxDurability != 0)
                product += $"Dur: {item.Durability}/{item.MaxDurability}";
            else
                product += "Indestructible";
        }
        int str = (byte)item.MinimumStrength, mag = (byte)item.MinimumMagic, dex = (byte)item.MinimumDexterity;
        if (str != 0 || mag != 0 || dex != 0) {
            if (product.Length != 0) product += ",  ";
            product += "Required:";
            if (str != 0) product += $" {str} Str";
            if (mag != 0) product += $" {mag} Mag";
            if (dex != 0) product += $" {dex} Dex";
        }
        result.Add(product);
        return result;
    }

    private void PrintStoreItem(ItemStateSnapshot item, int line, NativeUiFlags flags)
    {
        foreach (var text in ItemLines(item))
            AddSText(40, line++, text, flags, false);
    }

    private void ScrollVendorStore(IReadOnlyList<NativeStoreItem> items, int storeLimit, int index, bool selling = true)
    {
        ClearSText(5, 21);
        PreviousScrollPos = 5;
        for (var line = 5; line < 20 && index < storeLimit; line += 4) {
            var item = items[index];
            var color = NativeInfoBox.TextColorWithStatCheck(item.State);
            AddSText(20, line, NativeInfoBox.Name(item.State), color, true);
            AddSTextVal(line, (int)item.Price);
            PrintStoreItem(item.State, line + 1, color);
            NextScrollPos = line;
            index++;
        }
        if (selling) {
            if (CurrentLine != -1 && !lines[CurrentLine].IsSelectable && CurrentLine != BackButtonLine)
                CurrentLine = NextScrollPos;
        } else {
            NumTextLines = Math.Max(storeLimit - 4, 0);
        }
    }

    private void StartSmith()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 1, "Welcome to the", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 3, "Blacksmith's shop", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 7, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 10, "Talk to Griswold", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 12, "Buy basic items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 14, "Buy premium items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 16, "Sell items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Repair items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 20, "Leave the shop", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
        CurrentItemIndex = 20;
    }

    private IReadOnlyList<NativeStoreItem> VendorItems(NativeTalk page) => page == NativeTalk.SmithPremiumBuy ? data.Premium : data.Vendor;

    /** StartSmithBuy, StartSmithPremiumBuy, StartWitchBuy and StartHealerBuy. */
    private void StartVendorBuy(string title, IReadOnlyList<NativeStoreItem>? offers = null)
    {
        offers ??= data.Vendor;
        IsTextFullSize = true;
        HasScrollbar = true;
        ScrollPos = 0;
        RenderGold = true;
        AddSText(20, 1, title, NativeUiFlags.ColorWhitegold, false);
        AddSLine(3);
        ScrollVendorStore(offers, offers.Count, ScrollPos);
        AddItemListBackButton();
        CurrentItemIndex = offers.Count;
        NumTextLines = Math.Max(CurrentItemIndex - 4, 0);
    }

    /** StartSmithSell, StartSmithRepair, StartWitchSell, StartWitchRecharge and StartStorytellerIdentify. */
    private void StartPlayerList(IReadOnlyList<NativeStoreItem> items, string empty, string title)
    {
        IsTextFullSize = true;
        CurrentItemIndex = Math.Min(items.Count, MaxSellItems);
        RenderGold = true;
        if (CurrentItemIndex == 0) {
            HasScrollbar = false;
            AddSText(20, 1, empty, NativeUiFlags.ColorWhitegold, false);
            AddSLine(3);
            AddItemListBackButton(selectable: true);
            return;
        }
        HasScrollbar = true;
        ScrollPos = 0;
        AddSText(20, 1, title, NativeUiFlags.ColorWhitegold, false);
        AddSLine(3);
        ScrollVendorStore(items, CurrentItemIndex, ScrollPos, selling: false);
        AddItemListBackButton();
    }

    private void StartWitch()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 2, "Witch's shack", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Adria", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 14, "Buy items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 16, "Sell items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Recharge staves", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 20, "Restore mana", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 22, "Leave the shack", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(6);
        CurrentItemIndex = 20;
    }

    private void StoreNoMoney()
    {
        StartStore(OldActive);
        HasScrollbar = false;
        IsTextFullSize = true;
        RenderGold = true;
        ClearSText(5, 23);
        AddSText(0, 14, "You do not have enough gold", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
    }

    private void StoreNoRoom()
    {
        StartStore(OldActive);
        HasScrollbar = false;
        ClearSText(5, 23);
        AddSText(0, 14, "You do not have enough room in inventory", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
    }

    internal static string ConfirmPrompt(NativeTalk store) => store switch {
        NativeTalk.BoyBuy => "Do we have a deal?",
        NativeTalk.StorytellerIdentify => "Are you sure you want to identify this item?",
        NativeTalk.HealerBuy or NativeTalk.SmithPremiumBuy or NativeTalk.WitchBuy or NativeTalk.SmithBuy
            => "Are you sure you want to buy this item?",
        NativeTalk.WitchRecharge => "Are you sure you want to recharge this item?",
        NativeTalk.SmithSell or NativeTalk.WitchSell => "Are you sure you want to sell this item?",
        NativeTalk.SmithRepair => "Are you sure you want to repair this item?",
        _ => throw new InvalidOperationException($"Unknown store dialog {store}"),
    };

    private void StoreConfirm(NativeStoreItem item)
    {
        StartStore(OldActive);
        HasScrollbar = false;
        ClearSText(5, 23);
        var color = NativeInfoBox.TextColorWithStatCheck(item.State);
        AddSText(20, 8, NativeInfoBox.Name(item.State), color, false);
        AddSTextVal(8, (int)item.Price);
        PrintStoreItem(item.State, 9, color);
        AddSText(0, 15, ConfirmPrompt(OldActive), NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, false);
        AddSText(0, 18, "Yes", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 20, "No", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
    }

    private void StartBoy()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 2, "Wirt the Peg-legged boy", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSLine(5);
        if (data.BoyHasItem) {
            AddSText(0, 8, "Talk to Wirt", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
            AddSText(0, 12, "I have something for sale,", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
            AddSText(0, 14, "but it will cost 50 gold", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
            AddSText(0, 16, "just to take a look. ", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
            AddSText(0, 18, "What have you got?", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
            AddSText(0, 20, "Say goodbye", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        } else {
            AddSText(0, 12, "Talk to Wirt", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
            AddSText(0, 18, "Say goodbye", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        }
    }

    private void StartBoyBuy()
    {
        IsTextFullSize = true;
        HasScrollbar = false;
        RenderGold = true;
        AddSText(20, 1, "I have this item for sale:", NativeUiFlags.ColorWhitegold, false);
        AddSLine(3);
        if (data.Boy is { } boy) {
            var color = NativeInfoBox.TextColorWithStatCheck(boy.State);
            AddSText(20, 10, NativeInfoBox.Name(boy.State), color, true);
            AddSTextVal(10, (int)boy.Price);
            PrintStoreItem(boy.State, 11, color);
        }
        AddSLine(BackButtonLine - 1);
        AddSText(0, BackButtonLine, "Leave", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        lines[BackButtonLine].YOffset = 6;
    }

    private void StartHealer()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 1, "Welcome to the", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 3, "Healer's home", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Pepin", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 14, "Buy items", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Leave Healer's home", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
        CurrentItemIndex = 20;
    }

    private void StartStoryteller()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 2, "The Town Elder", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Cain", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 14, "Identify an item", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Say goodbye", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
    }

    /** The first quest topic line and the spacing of StartTalk and TalkEnter. */
    internal static (int First, int Spacing) TalkLayout(int topics)
        => topics > 6 ? (14 - topics / 2, 1) : (15 - topics, 2);

    private void StartTalk()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        var name = (uint)townerId < TownerNames.Length ? TownerNames[townerId] : "";
        AddSText(0, 2, $"Talk to {name}", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSLine(5);
        var (line, spacing) = TalkLayout(data.QuestTopics.Count);
        var gossipLine = line - 2;
        for (var i = 0; i < data.QuestTopics.Count; i++, line += spacing)
            AddSText(0, line, data.QuestTopicTitles[i], NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, gossipLine, "Gossip", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddOptionsBackButton();
    }

    private void StartTavern()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 1, "Welcome to the", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 3, "Rising Sun", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Ogden", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Leave the tavern", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
        CurrentItemIndex = 20;
    }

    private void StartBarmaid()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 2, "Gillian", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Gillian", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 14, "Access Storage", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Say goodbye", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
        CurrentItemIndex = 20;
    }

    private void StartDrunk()
    {
        IsTextFullSize = false;
        HasScrollbar = false;
        AddSText(0, 2, "Farnham the Drunk", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 9, "Would you like to:", NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, false);
        AddSText(0, 12, "Talk to Farnham", NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, true);
        AddSText(0, 18, "Say Goodbye", NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter, true);
        AddSLine(5);
        CurrentItemIndex = 20;
    }

    internal void StartStore(NativeTalk talk)
    {
        scrolled = null;
        RenderGold = false;
        ClearSText(0, NumStoreLines);
        switch (talk) {
        case NativeTalk.Smith: StartSmith(); break;
        case NativeTalk.SmithBuy:
            if (data.Vendor.Count == 0) {
                Active = NativeTalk.SmithBuy;
                OldLine = 12;
                StoreESC();
                return;
            }
            StartVendorBuy("I have these items for sale:");
            break;
        case NativeTalk.SmithPremiumBuy:
            // StartSmithPremiumBuy: with nothing for sale the Smith menu stays, on its premium row.
            if (data.Premium.Count == 0) {
                StartStore(NativeTalk.Smith);
                CurrentLine = 14;
                return;
            }
            StartVendorBuy("I have these premium items for sale:", data.Premium);
            break;
        case NativeTalk.SmithSell: StartPlayerList(data.Sell, "You have nothing I want.", "Which item is for sale?"); break;
        case NativeTalk.SmithRepair: StartPlayerList(data.Repair, "You have nothing to repair.", "Repair which item?"); break;
        case NativeTalk.Witch: StartWitch(); break;
        case NativeTalk.WitchBuy:
            if (data.Vendor.Count > 0) StartVendorBuy("I have these items for sale:");
            break;
        case NativeTalk.WitchSell: StartPlayerList(data.Sell, "You have nothing I want.", "Which item is for sale?"); break;
        case NativeTalk.WitchRecharge: StartPlayerList(data.Recharge, "You have nothing to recharge.", "Recharge which item?"); break;
        case NativeTalk.NoMoney: StoreNoMoney(); break;
        case NativeTalk.NoRoom: StoreNoRoom(); break;
        case NativeTalk.Confirm: StoreConfirm(tempItem!); break;
        case NativeTalk.Boy: StartBoy(); break;
        case NativeTalk.BoyBuy: StartBoyBuy(); break;
        case NativeTalk.Healer: StartHealer(); break;
        case NativeTalk.Storyteller: StartStoryteller(); break;
        case NativeTalk.HealerBuy:
            if (data.Vendor.Count > 0) StartVendorBuy("I have these items for sale:");
            break;
        case NativeTalk.StorytellerIdentify:
            StartPlayerList(data.Identify, "You have nothing to identify.", "Identify which item?");
            break;
        case NativeTalk.Gossip: StartTalk(); break;
        case NativeTalk.Tavern: StartTavern(); break;
        case NativeTalk.Drunk: StartDrunk(); break;
        case NativeTalk.Barmaid: StartBarmaid(); break;
        }
        CurrentLine = -1;
        for (var i = 0; i < NumStoreLines; i++) {
            if (lines[i].IsSelectable) {
                CurrentLine = i;
                break;
            }
        }
        Active = talk;
    }

    private int SelectedIndex(int line, int scroll) => scroll + (line - PreviousScrollPos) / 4;

    /** StoreESC, apart from qtextflag, which the caller dismisses first. */
    internal NativeStoreEffect? StoreESC()
    {
        switch (Active) {
        case NativeTalk.Smith:
        case NativeTalk.Witch:
        case NativeTalk.Boy:
        case NativeTalk.BoyBuy:
        case NativeTalk.Healer:
        case NativeTalk.Storyteller:
        case NativeTalk.Tavern:
        case NativeTalk.Drunk:
        case NativeTalk.Barmaid:
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        case NativeTalk.Gossip:
            StartStore(OldActive);
            CurrentLine = OldLine;
            break;
        case NativeTalk.SmithBuy: ReturnTo(NativeTalk.Smith, 12); break;
        case NativeTalk.SmithPremiumBuy: ReturnTo(NativeTalk.Smith, 14); break;
        case NativeTalk.SmithSell: ReturnTo(NativeTalk.Smith, 16); break;
        case NativeTalk.SmithRepair: ReturnTo(NativeTalk.Smith, 18); break;
        case NativeTalk.WitchBuy: ReturnTo(NativeTalk.Witch, 14); break;
        case NativeTalk.WitchSell: ReturnTo(NativeTalk.Witch, 16); break;
        case NativeTalk.WitchRecharge: ReturnTo(NativeTalk.Witch, 18); break;
        case NativeTalk.WitchRefillMana: ReturnTo(NativeTalk.Witch, 20); break;
        case NativeTalk.HealerBuy: ReturnTo(NativeTalk.Healer, 14); break;
        case NativeTalk.StorytellerIdentify: ReturnTo(NativeTalk.Storyteller, 14); break;
        case NativeTalk.StorytellerIdentifyShow: StartStore(NativeTalk.StorytellerIdentify); break;
        case NativeTalk.NoMoney:
        case NativeTalk.NoRoom:
        case NativeTalk.Confirm:
            StartStore(OldActive);
            CurrentLine = OldLine;
            ScrollPos = OldScrollPos;
            break;
        }
        return null;
    }

    private void ReturnTo(NativeTalk talk, int line)
    {
        StartStore(talk);
        CurrentLine = line;
    }

    internal void StoreUp()
    {
        if (CurrentLine == -1) return;
        if (HasScrollbar) {
            if (CurrentLine == PreviousScrollPos) {
                if (ScrollPos != 0) ScrollPos--;
                return;
            }
            CurrentLine--;
            while (!lines[CurrentLine].IsSelectable)
                CurrentLine = CurrentLine == 0 ? NumStoreLines - 1 : CurrentLine - 1;
            return;
        }
        CurrentLine = CurrentLine == 0 ? NumStoreLines - 1 : CurrentLine - 1;
        while (!lines[CurrentLine].IsSelectable)
            CurrentLine = CurrentLine == 0 ? NumStoreLines - 1 : CurrentLine - 1;
    }

    internal void StoreDown()
    {
        if (CurrentLine == -1) return;
        if (HasScrollbar) {
            if (CurrentLine == NextScrollPos) {
                if (ScrollPos < NumTextLines) ScrollPos++;
                return;
            }
            CurrentLine++;
            while (!lines[CurrentLine].IsSelectable)
                CurrentLine = CurrentLine == NumStoreLines - 1 ? 0 : CurrentLine + 1;
            return;
        }
        CurrentLine = CurrentLine == NumStoreLines - 1 ? 0 : CurrentLine + 1;
        while (!lines[CurrentLine].IsSelectable)
            CurrentLine = CurrentLine == NumStoreLines - 1 ? 0 : CurrentLine + 1;
    }

    internal void StorePrior()
    {
        if (CurrentLine == -1 || !HasScrollbar) return;
        if (CurrentLine == PreviousScrollPos) ScrollPos = Math.Max(ScrollPos - 4, 0);
        else CurrentLine = PreviousScrollPos;
    }

    internal void StoreNext()
    {
        if (CurrentLine == -1 || !HasScrollbar) return;
        if (CurrentLine == NextScrollPos) {
            if (ScrollPos < NumTextLines) ScrollPos += 4;
            if (ScrollPos > NumTextLines) ScrollPos = NumTextLines;
        } else {
            CurrentLine = NextScrollPos;
        }
    }

    /** StoreEnter for the server-backed client, apart from qtextflag. */
    internal NativeStoreEffect? StoreEnter()
    {
        switch (Active) {
        case NativeTalk.Smith: return SmithEnter();
        case NativeTalk.SmithBuy:
        case NativeTalk.WitchBuy:
        case NativeTalk.HealerBuy:
        case NativeTalk.SmithPremiumBuy:
            return VendorBuyEnter();
        case NativeTalk.SmithSell:
        case NativeTalk.WitchSell:
            return SellEnter();
        case NativeTalk.SmithRepair:
        case NativeTalk.WitchRecharge:
        case NativeTalk.StorytellerIdentify:
            return ServiceEnter();
        case NativeTalk.Witch: return WitchEnter();
        case NativeTalk.NoMoney:
        case NativeTalk.NoRoom:
            StartStore(OldActive);
            CurrentLine = OldLine;
            ScrollPos = OldScrollPos;
            return null;
        case NativeTalk.Confirm: return ConfirmEnter();
        case NativeTalk.Boy: return BoyEnter();
        case NativeTalk.BoyBuy: return BoyBuyEnter();
        case NativeTalk.Healer: return RootEnter(NativeTalk.Healer, 1, (14, NativeTalk.HealerBuy), 18);
        case NativeTalk.Storyteller: return RootEnter(NativeTalk.Storyteller, 4, (14, NativeTalk.StorytellerIdentify), 18);
        case NativeTalk.Gossip: return TalkEnter();
        case NativeTalk.StorytellerIdentifyShow:
            StartStore(NativeTalk.StorytellerIdentify);
            return null;
        case NativeTalk.Tavern: return RootEnter(NativeTalk.Tavern, 3, null, 18);
        case NativeTalk.Drunk: return RootEnter(NativeTalk.Drunk, 5, null, 18);
        case NativeTalk.Barmaid:
            if (CurrentLine == 14) {
                Active = NativeTalk.None;
                return new(NativeStoreEffectKind.OpenStash);
            }
            return RootEnter(NativeTalk.Barmaid, 7, null, 18);
        }
        return null;
    }

    private NativeStoreEffect? StartGossip(NativeTalk from, int towner)
    {
        townerId = towner;
        OldLine = CurrentLine;
        OldActive = from;
        StartStore(NativeTalk.Gossip);
        return null;
    }

    /** A vendor sub-page needs the host store open first; the caller starts it once the stock arrives. */
    private NativeStoreEffect? StartVendorPage(NativeTalk page)
    {
        if (!data.StoreReady) return new(NativeStoreEffectKind.OpenStore, Then: page);
        StartStore(page);
        return null;
    }

    private NativeStoreEffect? RootEnter(NativeTalk store, int towner, (int Line, NativeTalk Page)? page, int leave)
    {
        if (CurrentLine == 12) return StartGossip(store, towner);
        if (page is { } open && CurrentLine == open.Line) return StartVendorPage(open.Page);
        if (CurrentLine == leave) {
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        }
        return null;
    }

    private NativeStoreEffect? SmithEnter()
    {
        switch (CurrentLine) {
        case 10: return StartGossip(NativeTalk.Smith, 0);
        case 12: return StartVendorPage(NativeTalk.SmithBuy);
        case 14: return StartVendorPage(NativeTalk.SmithPremiumBuy);
        case 16: return StartVendorPage(NativeTalk.SmithSell);
        case 18: return StartVendorPage(NativeTalk.SmithRepair);
        case 20:
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        }
        return null;
    }

    private NativeStoreEffect? WitchEnter()
    {
        switch (CurrentLine) {
        case 12: return StartGossip(NativeTalk.Witch, 6);
        case 14: return StartVendorPage(NativeTalk.WitchBuy);
        case 16: return StartVendorPage(NativeTalk.WitchSell);
        case 18: return StartVendorPage(NativeTalk.WitchRecharge);
        case 20:
            // WitchRefillManaEnterImpl: open Adria, refill, close the vendor and the dialog.
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.RefillMana);
        case 22:
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        }
        return null;
    }

    private NativeTalk RootOf(NativeTalk page) => page switch {
        NativeTalk.SmithBuy or NativeTalk.SmithSell or NativeTalk.SmithRepair or NativeTalk.SmithPremiumBuy => NativeTalk.Smith,
        NativeTalk.WitchBuy or NativeTalk.WitchSell or NativeTalk.WitchRecharge => NativeTalk.Witch,
        NativeTalk.HealerBuy => NativeTalk.Healer,
        _ => NativeTalk.Storyteller,
    };

    private static int BackLine(NativeTalk page) => page switch {
        NativeTalk.SmithBuy => 12,
        NativeTalk.SmithPremiumBuy => 14,
        NativeTalk.SmithSell => 16,
        NativeTalk.SmithRepair => 18,
        NativeTalk.WitchBuy => 14,
        NativeTalk.WitchSell => 16,
        NativeTalk.WitchRecharge => 18,
        _ => 14,
    };

    private bool RememberSelection(out NativeStoreItem? item)
    {
        item = null;
        if (CurrentLine == BackButtonLine) {
            ReturnTo(RootOf(Active), BackLine(Active));
            return false;
        }
        OldLine = CurrentLine;
        OldScrollPos = ScrollPos;
        OldActive = Active;
        var items = Active is NativeTalk.SmithBuy or NativeTalk.WitchBuy or NativeTalk.HealerBuy or NativeTalk.SmithPremiumBuy
            ? VendorItems(Active) : PlayerItems(Active);
        var index = SelectedIndex(CurrentLine, ScrollPos);
        if (index < 0 || index >= items.Count) return false;
        item = items[index];
        return true;
    }

    private bool PlayerCanAfford(uint price) => data.Gold >= price;

    private NativeStoreEffect? VendorBuyEnter()
    {
        if (!RememberSelection(out var item)) return null;
        if (!PlayerCanAfford(item!.Price)) {
            StartStore(NativeTalk.NoMoney);
            return null;
        }
        if (!data.CanPlace(item.State)) {
            StartStore(NativeTalk.NoRoom);
            return null;
        }
        tempItem = item;
        StartStore(NativeTalk.Confirm);
        return null;
    }

    /** StoreGoldFit: the sale price fits in the item's own cells or the remaining gold room. */
    internal static bool StoreGoldFit(NativeStoreItem item, int roomForGold)
    {
        var cost = (long)item.Price;
        var itemRoom = Math.Max(1, (int)item.State.InventoryWidth) * Math.Max(1, (int)item.State.InventoryHeight) * NativeItemRules.MaxGold;
        return cost <= itemRoom || cost <= itemRoom + roomForGold;
    }

    private NativeStoreEffect? SellEnter()
    {
        if (!RememberSelection(out var item)) return null;
        if (!StoreGoldFit(item!, data.RoomForGold)) {
            StartStore(NativeTalk.NoRoom);
            return null;
        }
        tempItem = item;
        StartStore(NativeTalk.Confirm);
        return null;
    }

    private NativeStoreEffect? ServiceEnter()
    {
        if (!RememberSelection(out var item)) return null;
        if (!PlayerCanAfford(item!.Price)) {
            StartStore(NativeTalk.NoMoney);
            return null;
        }
        tempItem = item;
        StartStore(NativeTalk.Confirm);
        return null;
    }

    private NativeStoreEffect? BoyEnter()
    {
        if (data.BoyHasItem && CurrentLine == 18) {
            // BoyEnter: PlayerCanAfford(50), then the host takes the 50 gold (TakePlrsMoney) for the look.
            if (!PlayerCanAfford(BoyViewFee)) {
                BoyNoMoney();
                return null;
            }
            // The host shows the item once it has taken the fee; BoyLookAnswered then opens the page.
            if (data.BoyWithheld) {
                BoyLookPending = true;
                return new(NativeStoreEffectKind.ViewBoyItem);
            }
            StartStore(NativeTalk.BoyBuy);
            return new(NativeStoreEffectKind.ViewBoyItem);
        }
        if (CurrentLine != 8 && data.BoyHasItem || CurrentLine != 12 && !data.BoyHasItem) {
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        }
        return StartGossip(NativeTalk.Boy, 8);
    }

    /** A look sent to the host and not yet answered. */
    internal bool BoyLookPending { get; private set; }

    /** The host took the fee (the item is now in the data) or refused it (the native not-enough-gold page). */
    internal void BoyLookAnswered(bool paid)
    {
        if (!BoyLookPending) return;
        BoyLookPending = false;
        if (Active != NativeTalk.Boy) return;
        if (paid && data.Boy is not null) StartStore(NativeTalk.BoyBuy);
        else BoyNoMoney();
    }

    /** No answer came (a lost connection or a timeout): back to Wirt's menu, without claiming the gold was short. */
    internal void BoyLookUnanswered()
    {
        if (!BoyLookPending) return;
        BoyLookPending = false;
        if (Active == NativeTalk.Boy) StartStore(NativeTalk.Boy);
    }

    private void BoyNoMoney()
    {
        OldActive = NativeTalk.Boy;
        OldLine = 18;
        OldScrollPos = ScrollPos;
        StartStore(NativeTalk.NoMoney);
    }

    private NativeStoreEffect? BoyBuyEnter()
    {
        if (CurrentLine != 10 || data.Boy is not { } boy) {
            Active = NativeTalk.None;
            return new(NativeStoreEffectKind.Close);
        }
        OldActive = NativeTalk.BoyBuy;
        OldScrollPos = ScrollPos;
        OldLine = 10;
        if (!PlayerCanAfford(boy.Price)) {
            StartStore(NativeTalk.NoMoney);
            return null;
        }
        if (!data.CanPlace(boy.State)) {
            StartStore(NativeTalk.NoRoom);
            return null;
        }
        tempItem = boy;
        StartStore(NativeTalk.Confirm);
        return null;
    }

    /** ConfirmEnter: Yes sends the host command and refreshes the list; No returns to the selection. */
    private NativeStoreEffect? ConfirmEnter()
    {
        if (CurrentLine == 18 && tempItem is { } item) {
            var kind = OldActive switch {
                NativeTalk.SmithBuy or NativeTalk.WitchBuy or NativeTalk.BoyBuy or NativeTalk.HealerBuy => NativeStoreEffectKind.Purchase,
                NativeTalk.SmithPremiumBuy => NativeStoreEffectKind.PurchasePremium,
                NativeTalk.SmithSell or NativeTalk.WitchSell => NativeStoreEffectKind.Sell,
                NativeTalk.SmithRepair => NativeStoreEffectKind.Repair,
                NativeTalk.WitchRecharge => NativeStoreEffectKind.Recharge,
                _ => NativeStoreEffectKind.Identify,
            };
            StartStore(OldActive);
            return new(kind, item);
        }
        StartStore(OldActive);
        if (CurrentLine == BackButtonLine) return null;
        CurrentLine = OldLine;
        ScrollPos = Math.Min(OldScrollPos, NumTextLines);
        while (CurrentLine != -1 && !lines[CurrentLine].IsSelectable)
            CurrentLine--;
        return null;
    }

    private NativeStoreEffect? TalkEnter()
    {
        if (CurrentLine == BackButtonLine) {
            StartStore(OldActive);
            CurrentLine = OldLine;
            return null;
        }
        var (line, spacing) = TalkLayout(data.QuestTopics.Count);
        if (CurrentLine == line - 2)
            return data.Gossip is { } gossip ? new(NativeStoreEffectKind.Speech, Speech: gossip) : null;
        foreach (var topic in data.QuestTopics) {
            if (line == CurrentLine) return new(NativeStoreEffectKind.Speech, Speech: topic);
            line += spacing;
        }
        return null;
    }

    /** CheckStoreBtn: a click outside the window closes the store; a click on a row selects and enters it. */
    internal NativeStoreClick CheckStoreBtn(int x, int y)
    {
        var window = IsTextFullSize ? new NativeUiRect(24, PaddingTop - 7, 591, 303) : new NativeUiRect(344, PaddingTop - 7, 271, 303);
        if (!window.Contains(x, y)) return NativeStoreClick.Outside;
        if (CurrentLine == -1) return NativeStoreClick.None;
        var relativeY = y - PaddingTop;
        if (HasScrollbar && x > 600) {
            var row = relativeY / SmallLineHeight;
            return row == 4 ? NativeStoreClick.ScrollUp : row == 20 ? NativeStoreClick.ScrollDown : NativeStoreClick.None;
        }
        var line = relativeY / SmallLineHeight;
        if (line < 5) return NativeStoreClick.None;
        if (line >= BackButtonLine + 1) line = BackButtonLine;
        if (HasScrollbar && line <= 20 && !lines[line].IsSelectable) {
            if (lines[line - 2].IsSelectable) line -= 2;
            else if (lines[line - 1].IsSelectable) line--;
        }
        if (lines[line].IsSelectable || HasScrollbar && line == BackButtonLine) {
            CurrentLine = line;
            return NativeStoreClick.Enter;
        }
        return NativeStoreClick.None;
    }

    /** PrintSString: the text rectangle of a row in 640x480 coordinates. */
    internal NativeUiRect RowRect(int line, int? marginOverride = null)
    {
        var margin = marginOverride ?? lines[line].X;
        var x = PaddingTop + margin + (IsTextFullSize ? 0 : 320);
        var y = PaddingTop + line * SmallLineHeight + lines[line].YOffset;
        var width = IsTextFullSize ? 575 : 255;
        if (HasScrollbar && line >= 4 && line <= 20) width -= 9;
        width -= margin * 2;
        return new(x, y, width, 0);
    }

    /** DrawSSlider: the thumb's offset below the first track cell. */
    internal int SliderThumbOffset(int y1 = 4, int y2 = 20)
    {
        var line = CurrentLine == BackButtonLine ? OldLine : CurrentLine;
        return CurrentItemIndex > 1
            ? 1000 * (ScrollPos + (line - PreviousScrollPos) / 4) / (CurrentItemIndex - 1) * (y2 * 12 - y1 * 12 - 24) / 1000
            : 0;
    }
}

internal enum NativeStoreClick { None, Outside, Enter, ScrollUp, ScrollDown }
