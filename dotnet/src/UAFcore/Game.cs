using UAF.Data;
using UAF.Media;
using UAF.Rules;
using UAF.Scripting;
using UAF.Serialization;

namespace UAFcore;

/// <summary>Which way the party faces. Masked with <c>&amp;3</c> by the original.</summary>
/// <remarks>
/// Four cardinal directions, not eight. The C++ never names an enum for this, but
/// <c>GlobalData.cpp:2359</c> rejects <c>facing &gt; 3</c> and <c>Viewport.cpp:3680</c> computes
/// the right-hand direction as <c>(facing + 1) &amp; 3</c>, which fixes both the range and the
/// rotation order.
/// </remarks>
public enum Facing
{
    North = 0,
    East = 1,
    South = 2,
    West = 3,
}

/// <summary>
/// The engine's state machine and renderer, with no knowledge of SDL, windows or timers.
/// </summary>
/// <remarks>
/// <para>
/// Everything here is driven by <see cref="Update"/> and observed through <see cref="Render"/>, so
/// the whole engine can be exercised from a test with a recorded input source and a headless
/// presenter. That is the point of the split: the C++ engine's equivalent logic is entangled with
/// a live DirectX device, which is why it has no automated tests at all.
/// </para>
/// <para>
/// <b>Scope.</b> This walks a party around a level, runs the events that need only text and a
/// menu — text statements, the three question forms, NPC dialogue — plus the two that need no
/// input at all, and follows their chains. It does not run combat, shops, or anything needing
/// party state: those are named rather than executed, which is deliberate and visible on screen.
/// </para>
/// </remarks>
public sealed class Game
{
    private readonly LoadedDesign design;
    private readonly Surface screen;

    public Game(LoadedDesign design, int width = 640, int height = 480, int levelIndex = 0,
                bool startAtMenu = false)
    {
        ArgumentNullException.ThrowIfNull(design);

        // The second parameter is the screen WIDTH, and the thing a caller most often wants to
        // pass second is the level. `new Game(design, 254)` is a 254-pixel-wide game, not level
        // 254, and without this it succeeds quietly and goes wrong much later -- which is exactly
        // what happened in EventTypeCoverageTests. Levels run to 255, so anything that small is
        // far likelier to be one than a screen.
        if (width < 256 || height < 256)
        {
            throw new ArgumentOutOfRangeException(
                width < 256 ? nameof(width) : nameof(height),
                $"A {width} x {height} screen is too small to be one. If you meant a level, the "
                + "parameter is named: new Game(design, levelIndex: n).");
        }

        this.design = design;
        screen = new Surface(width, height);
        LevelIndex = levelIndex;
        SaveDirectory = Path.Combine(design.Root, "Saves");

        // A carried item names its m_uniqueName; the fuller m_idName is what a player should see,
        // so the treasure list cannot be built without the item database.
        Runner.ItemNames = id => design.Item(id)?.Names.IdName;

        // READY needs the record itself: how many hands the thing takes, and which slot it goes in.
        Runner.ItemDatabase = design.Item;

        // DEPOSIT moves an item out of the party and into a vault, so the screen needs the vaults.
        // A lookup, not the object: Vaults is not built until further down this constructor, and
        // loading a save replaces it outright.
        Runner.Vaults = () => Vaults;

        // SELL asks in the design's own name for the coin it pays in, and pays the CHARACTER who
        // was carrying the thing rather than the party's pooled purse -- see EventRunner.AnswerSale.
        Runner.SellCurrencyName = () => Money is { } coins ? coins[coins.BaseType].Name : "GOLD";
        Runner.ApplySale = price =>
        {
            if (Money is { } paidIn && Party?.Active is { } seller)
            {
                seller.Purse.Add(paidIn.BaseType, price);
            }
        };

        // VIEW shows whoever is active. Built here rather than in the runner, which has no party.
        Runner.ActiveCharacterSheet = () => Party?.Active is { } active
            ? CharacterSheetBuilder.Build(active, design.Baseclasses, design.Item)
            : null;

        // A random event's branch needs the level's event list and the dice, neither of which the
        // runner has. Dice is read through the property so a test that replaces it still counts.
        Runner.ChooseRandomBranch = random =>
            RandomEventChoice.Pick(random, id => events?.ById(id) is not null, sides => Dice(sides));


        LoadLevel(levelIndex);

        // The engine's own defaults, from GLOBAL_STATS. A design says where a new party starts.
        X = design.Globals.StartX;
        Y = design.Globals.StartY;
        Facing = (Facing)(design.Globals.StartFacing & 3);
        Minutes = design.Globals.StartTime;

        // setPartyLevelState marks the square the party is placed on (Party.cpp:2974), so the
        // starting square counts as seen before anyone has taken a step.
        Visited.SetVisited(levelIndex, X, Y);

        World = WorldState.FromDesign(design.Globals.Quests, design.Globals.SpecialItems,
                                      design.Globals.Keys);

        // Special items and keys are global rather than carried, so they live on World -- which
        // is why this is wired after it exists rather than beside the other runner callbacks.
        Runner.ApplySpecialItems = special => SpecialItems.Apply(special, World);

        // Quests share that store, and a quest event can set an item's or a key's stage instead.
        Runner.ResolveQuest = (quest, accepted) =>
            Quests.Resolve(quest, accepted, World, id => events?.ById(id) is not null);

        // A logic block reads and writes more of the game than any other event -- attributes in
        // four scopes, the quest table, the party roster -- so it gets an adapter rather than a
        // callback each. The quest map is here because a block names a quest where the rest of the
        // engine uses its id.
        LogicBlockHost = new GameLogicBlockHost(
            this,
            design.Globals.Quests
                .GroupBy(q => q.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal));

        Runner.ResolveLogicBlock = block =>
            LogicBlockRun.Run(block, LogicBlockHost, id => events?.ById(id) is not null);

        Globals.Load(design.Globals.Attributes);

        Money = design.Globals.Money is { } currency
            ? MoneyRules.FromDesign(currency)
            : MoneyRules.Default;
        StagedCombatMoney = new Purse(Money);
        Party = new Party { Pooled = new Purse(Money) };
        Vaults = new GlobalVaults(Money);

        // A stand-in party -- see the remarks on the property. Normal application startup uses
        // startAtMenu and builds the party through the real start/roster flow instead.
        if (!startAtMenu)
        {
            foreach (var member in design.Globals.Characters.Take(6))
            {
                Party.Add(new Character(member, Money));
            }
        }

        // Damage and healing act on the party through PartyAffect, so neither needs the player to
        // choose anyone -- unlike WhoTries and WhoPays, which act on the active character.
        Runner.ApplyDamage = damage =>
        {
            var hurt = EventDamage.Apply(damage, Party, sides => Dice(sides));
            Message = hurt.TotalDamage > 0
                ? $"The party takes {hurt.TotalDamage} damage."
                : "The party is unharmed.";
        };

        // TAB cycles the active party member, which is how the format answers "who tries" and
        // "who pays" -- there is no selection screen; see EventRunner.TabParty.
        Runner.TabParty = () =>
        {
            if (Party.Count > 0)
            {
                Party.ActiveCharacter = (Party.ActiveCharacter + 1) % Party.Count;
            }
        };

        // Saves live beside the design (rte.SaveDir is m_designDir + "Saves\"), so the slot
        // screens read the same folder the reference writes.
        Runner.SaveSlotsAvailable = () => SaveSlots.Under(SaveDirectory);

        Runner.SaveToSlot = SaveToSlot;
        Runner.LoadFromSlot = LoadFromSlot;

        // Every global character is part of the design's roster: SomethingWild ships 23
        // pre-generated characters without setting the per-record IsPreGen flag.
        Runner.AvailableCharacters = () => CharacterRoster.Build(
            SaveDirectory, design.Globals.Characters, Party.Members.Select(m => m.Name),
            includeAllDesignCharacters: true);
        Runner.RosterOrigin = () =>
            design.Config.TryGetPoint("SELECT_ADD_CHARACTER_MENU_XY", out int rx, out int ry,
                                      consume: false)
                ? (rx, ry)
                : (50, 70);

        Runner.ApplyRoster = ApplyRoster;

        Runner.ArtFor = step => ArtPicker.Available(
            Path.Combine(design.Root, "Art"),
            step is CreationStep.Icon ? ArtPicker.IconPattern : ArtPicker.SmallPicturePattern);

        Runner.RollPercent = sides => Dice(sides);
        Runner.SaveCreatedCharacter = SaveCreatedCharacter;
        Runner.StatsForCreation = StatsForCreation;
        Runner.StatsForActiveMember = StatsForActiveMember;

        // With no scripting layer this list is always empty and the entry stays dark, which is
        // what the reference does for a design that has not written the two hooks.
        Runner.ClassChangesFor = ClassChangesForActiveMember;
        Runner.CanChangeClassHere = () => ClassChangesForActiveMember().Count > 0;
        Runner.ApplyClassChange = ChangeActiveMemberClass;

        // Each step's offers come off the design's own tables, and class depends on the two
        // choices before it -- which is why the wizard's order is what it is.
        Runner.CreationChoicesFor = making => making.Step switch
        {
            CreationStep.Race => CreationChoices.Races(design.Races),
            CreationStep.Gender => CreationChoices.Genders,
            CreationStep.Class => CreationChoices.ClassesFor(
                making.RaceId, design.Classes, design.Races, design.Baseclasses,
                record => ClassAllowedByScript(record, making.RaceId, making.Gender)),
            CreationStep.Alignment => CreationChoices.Alignments,
            _ => [],
        };
        Runner.ActiveCharacterName = () => Party.Active?.Name ?? "THIS CHARACTER";
        Runner.ExpandText = ExpandText;
        Runner.PartyJournal = () => Party.Journal;
        Runner.PartySize = () => Party.Count;
        Runner.PartySpeed = () => Party.Speed;
        Runner.AdvanceClock = minutes => Minutes += minutes;
        Runner.ZoneHere = ZoneHere;
        Runner.InCombat = () => Combat is not null;
        Runner.CanCastSpells = () =>
            Party.Active is { } who && SpellPermissions.CanCast(who, DeniedByScript(who));
        Runner.CanMemorizeSpells = () =>
            Party.Active is { } who
            && SpellPermissions.CanMemorize(who, SpellPermissions.ForTheMagicMenu);

        // No scripting layer, so no design names the SCRIBE entry and it stays dark -- which is
        // what the reference does for the same reason.
        Runner.ScribeLabel = () => null;

        // Pooled money is the party's to give; otherwise it comes out of one purse.
        Runner.DonationMaximum = () => (int)DonatingPurse().Total();

        Runner.AppraiseKind = kind =>
        {
            var purse = Party.Active?.Purse;
            var config = kind == Valuable.Gem
                ? design.Globals.Money?.Gems
                : design.Globals.Money?.Jewelry;

            int held = kind == Valuable.Gem
                ? purse?.Gems.Count ?? 0
                : purse?.Jewelry.Count ?? 0;

            // Only the name and the count: whether the service offers this kind is the shop's
            // flag, and the runner has it.
            return (config?.Name ?? kind.ToString().ToUpperInvariant(), held);
        };

        Runner.TakeForAppraisal = kind =>
        {
            if (Party.Active is not { } who)
            {
                return 0;
            }

            var config = kind == Valuable.Gem
                ? design.Globals.Money?.Gems
                : design.Globals.Money?.Jewelry;

            if (config is null)
            {
                return 0;
            }

            if (kind == Valuable.Gem)
            {
                who.Purse.RemoveGems(1);
            }
            else
            {
                who.Purse.RemoveJewelry(1);
            }

            return Appraisal.Value(
                config, (count, sides) => DiceExpression.Roll(count, sides, Dice));
        };

        Runner.ApplyAppraisal = (kind, value, decision) =>
        {
            if (Party.Active is not { } who)
            {
                return;
            }

            if (decision == Appraised.Sell)
            {
                who.Purse.Add(Money.BaseType, value);
                return;
            }

            // KEEP makes it inventory rather than money: an item named after the design's own
            // gem or jewellery type, worth what it appraised at.
            var config = kind == Valuable.Gem
                ? design.Globals.Money?.Gems
                : design.Globals.Money?.Jewelry;

            who.Items.Add(new ItemInstance(0, config?.Name ?? "", 0, Inventory.NotReady,
                                           1, 1, value, 0, 0));
        };

        Runner.ActiveCharacterOkay = () => Party.Active?.Status == CharacterStatus.Okay;

        Runner.CastableSpells = () => Party.Active is { } who
            ? NonCombatCast.Castable(who.Book, CastingEnvironment.Camp, design.Spell)
            : [];
        Runner.CastableSpellsFor = environment => Party.Active is { } who
            ? NonCombatCast.Castable(who.Book, environment, design.Spell)
            : [];
        Runner.CanCreateCharacter = () => (design.Globals.Flags & 1) != 0;

        Runner.CastSpell = spellId =>
            CastNonCombat(spellId, Party.Active is { } who
                                     && who.Book.Find(spellId) is { Memorized: > 0 });

        Runner.CastItemSpell = spellId => CastNonCombat(spellId, memorized: true,
                                                        requireCaster: false);

        CastRefusal CastNonCombat(string spellId, bool memorized, bool requireCaster = true)
        {
            if (Party.Active is not { } who)
            {
                return CastRefusal.CannotCast;
            }

            var record = design.Spell(spellId);
            int casterLevel = record is null
                ? SpellCasterLevel.CasterOwnLevel
                : SpellCasterLevel.Find(record, who, Scripts, ScriptHost);

            var plan = NonCombatCast.Plan(who, Party.Members, record, memorized, casterLevel,
                                          requireCaster);

            if (plan.NeedsSelection)
            {
                return CastRefusal.NeedsTargets;
            }

            if (plan.Refusal is not CastRefusal.None)
            {
                return plan.Refusal;
            }

            PartyCasting.Cast(who, Party.Members, plan.Targets, record, sides => Dice(sides),
                              NextActiveSpellKey, Minutes, castingLevel: plan.CasterLevel);

            return CastRefusal.None;
        }

        Runner.BeginAiming = spellId =>
        {
            if (design.Spell(spellId) is not { } record || Party.Active is not { } who)
            {
                return null;
            }

            var targeting = (SpellTargeting)record.Targeting;

            // The reference evaluates each parameter as class dice through EvalDiceAsClass; the
            // only symbol any shipped spell uses is `level`, which DiceSymbols resolves.
            int Roll(DicePlus dice) =>
                NewCharacter.Roll(dice, (count, sides) => DiceExpression.Roll(count, sides, Dice),
                                  new DiceSymbols(true, null, who.ClassId,
                                                  PartyCasting.CasterLevel(who)).Resolver,
                                  out _) ?? 0;

            return new SpellTargetSelection(
                targeting,
                SpellTargets.Setup(targeting,
                                   SpellParameters.Quantity(record, Roll),
                                   SpellParameters.Range(record, Roll),
                                   SpellParameters.Width(record, Roll),
                                   SpellParameters.Height(record, Roll),
                                   Party.Count, inCombat: false),
                Party.Count);
        };

        Runner.HitDiceOf = slot =>
            slot >= 0 && slot < Party.Count ? Party.Members[slot].Record.NumberOfHitDice : 0;

        Runner.CastAtTargets = (spellId, slots) =>
        {
            if (Party.Active is not { } who)
            {
                return;
            }

            var chosen = slots.Where(s => s >= 0 && s < Party.Count)
                              .Select(s => Party.Members[s])
                              .ToList();

            PartyCasting.Cast(who, Party.Members, chosen, design.Spell(spellId),
                              sides => Dice(sides), NextActiveSpellKey, Minutes);
        };

        // FIX runs now that a permanent spell writes hit points rather than layering an adjustment
        // over them: healing raises the raw value, WantsFixing eventually stops saying yes, and
        // the loop ends. In camp each cast also spends a memorised copy, which ends it a second
        // way. See FixSpells for why both matter.
        Runner.ApplyFix = environment => FixSpells.Run(
            FixSpellBook, Party.Members, environment,
            count => Dice(count) - 1,                      // randomMT() % n
            (spellId, who, where) => WantsFixing(spellId, who, where),
            (caster, spellId, target) => PartyCasting.Cast(
                caster, Party.Members, [target], design.Spell(spellId), sides => Dice(sides),
                NextActiveSpellKey, Minutes,
                freeOfCharge: environment == FixEnvironment.Temple),
            TempleBishop);

        // The design's moneyData.GetWeight(): how many coins make a unit of encumbrance.
        Runner.CanAfford = cost =>
            Party.Active is { } who && Shopping.CanAfford(who, Party, Money.BaseType, cost);

        Runner.PayCost = cost =>
        {
            if (Party.Active is { } who)
            {
                Shopping.Pay(who, Party, Money.BaseType, cost);
            }
        };

        // The inventory screen's three pieces of live state. The character owns the pack; the
        // runner only edits the copy it is handed.
        Runner.ActiveCharacterItems = () => Party.Active?.Carried;
        Runner.ApplyItemChange = changed =>
        {
            if (Party.Active is { } who)
            {
                who.ApplyItems(changed);
            }
        };
        Runner.DropItem = DropItemOnFloor;

        // EXAMINE runs the item's own scripts, so it needs the design's script table and the
        // active character's record -- neither of which the runner has.
        Runner.ExamineItem = row =>
        {
            if (Party.Active is not { } who
                || row < 0 || row >= who.Items.Count
                || design.Item(who.Items[row].ItemId) is not { } record)
            {
                return string.Empty;
            }

            using var frame = ScriptHost.Context.Push();
            ScriptHost.Context.Set(GpdlContext.Character, who.CharacterId);
            ScriptHost.Context.Set(GpdlContext.Item, who.Items[row].ItemId);

            return ItemExamine.Choose(who.Record, record, Scripts, ScriptHost);
        };

        // TRADE hands a row from a remembered giver to whoever TAB left active, so the whole move
        // belongs here -- the runner has one character's items and this needs two.
        Runner.GiverIndex = () => Party.ActiveCharacter;

        Runner.GiveItemTo = (giverIndex, row) =>
        {
            if (giverIndex < 0 || giverIndex >= Party.Members.Count
                || Party.Active is not { } taker)
            {
                return InventoryBundles.TradeRefusal.NoSuchItem;
            }

            var giver = Party.Members[giverIndex];
            int coinWeight = design.Globals.Money?.Weight ?? 0;

            var from = new List<ItemInstance>(giver.Items);
            var to = ReferenceEquals(giver, taker) ? from : [.. taker.Items];

            var refusal = InventoryBundles.Trade(
                from, row, to, toSelf: ReferenceEquals(giver, taker), design.Item,
                takerCarrying: Shopping.Carried(taker, coinWeight, design.Item),
                maxCarried: Shopping.MaxCarried(taker),
                weigh: item => Shopping.ItemWeight(item.ItemId, design.Item(item.ItemId),
                                                   item.Quantity, coinWeight));

            if (refusal is InventoryBundles.TradeRefusal.None)
            {
                giver.Items.Clear();
                giver.Items.AddRange(from);

                if (!ReferenceEquals(giver, taker))
                {
                    taker.Items.Clear();
                    taker.Items.AddRange(to);
                }
            }

            return refusal;
        };

        Runner.BuyItem = (itemId, factor) =>
            Party.Active is { } who
                ? Shopping.Buy(who, Party, itemId, design.Item(itemId), factor,
                               design.Globals.Money?.Weight ?? 0, design.Item)
                : BuyRefusal.NotWell;

        Runner.TempleSpellsFor = () =>
        {
            if (Runner.Current is not TempleEvent temple)
            {
                return [];
            }

            var book = new SpellList();
            foreach (var spell in temple.TempleSpells.Spells)
            {
                book.Add(spell.SpellId, spell.Level, spell.Memorized).Selected = spell.Selected;
            }

            return TempleSpells.Offered(
                book, Prices.FactorOf(temple.CostFactor), temple.MaxLevel,
                id => design.Spell(id) is { } s ? (s.Name, s.Level, s.CastCost) : null);
        };

        Runner.ApplyDonation = amount =>
            TempleDonations.Give(DonatingPurse(), amount, Runner.TotalDonated);

        Runner.MemorizeFor = () => Party.Active is { } who
            ? MemorizeList.Build(who.Book.Entries, SchoolAndLevelOf, SchoolAbilitiesOf(who),
                                 who.Record.SpellAdjustments)
            : null;

        Runner.ApplyMemorize = list =>
        {
            if (Party.Active is { } who)
            {
                list.Commit(who.Book);
            }
        };
        Runner.ProcessTime = (minutes, resting) =>
        {
            var passed = PartyTime.Advance(
                Party, restClock, minutes, resting, newDay: NewDayCrossed(minutes),
                canCast: who => SpellPermissions.CanCast(who),
                nameOf: id => design.Spell(id)?.Name ?? id);

            LastTimePassed = passed;

            if (passed.Memorized is { Length: > 0 } announcement)
            {
                Message = announcement;
            }
        };

        // Opening the rest screen seeds its duration from what the party needs to memorise, and
        // wakes anyone unconscious -- both in the reference's OnInitialEvent.
        Runner.BeginRest = () =>
        {
            PartyTime.BeginResting(Party);
            return Party.Members.Sum(RestTimeFor);
        };
        Runner.RestEventThisMinute = RestEventThisMinute;
        Runner.MoveActive = earlier =>
        {
            if (earlier)
            {
                Party.MoveActiveEarlier();
            }
            else
            {
                Party.MoveActiveLater();
            }
        };

        // TALK's three conditions, from the record the character was read from. Nothing wired
        // this before, so the entry was dark by omission rather than by rule.
        Runner.TalkForActive = () => Party.Active is { } who
            ? new EventRunner.TalkOption(
                who.Record.TalkEvent, who.Record.TalkLabel,
                who.Record.DisableTalkIfDead != 0 && who.Status != CharacterStatus.Okay)
            : default;

        Runner.TalkEventOfActive = () => Party.Active?.Record.TalkEvent ?? 0;
        Runner.ApplyPartyConfirm = ApplyPartyConfirm;

        // QUIT ends the run loop; the host owns it, so the screen asks the host.
        Runner.QuitGame = () => Running = false;

        // The party menu's TRAIN entry is dark unless all three conditions hold, and it is
        // recomputed on every pass because TAB can change who is standing at the counter.
        TrainingRules RulesFor(Character who) =>
            new(id => design.Baseclasses?.GetValueOrDefault(id),
                baseclass => design.LevelCap(who, baseclass),
                id => design.Classes?.GetValueOrDefault(id));

        Runner.CanTrainHere = hall =>
            Party.Active is { } who && Training.CanTrain(hall, who, RulesFor(who));

        Runner.ApplyTraining = hall =>
            Party.Active is { } who
                ? Training.Train(hall, who, RulesFor(who),
                                 (count, sides) => DiceExpression.Roll(count, sides, Dice))
                : TrainingOutcome.Refused(TrainingRefusal.NotReady);

        Runner.ResolveWhoTries = trial =>
        {
            var attempt = Party.Active is { } who
                ? EventWhoTries.Attempt(trial, who, sides => Dice(sides))
                : default;

            // The design gets to take a success away, but never to grant one -- the hook runs
            // only when the checks already passed.
            bool succeeded = attempt.Succeeded
                             && !WhoTriesVeto.Vetoes(trial, attempt.Succeeded, Scripts, ScriptHost);

            Message = succeeded ? "Success." : "It does not work.";
            return EventWhoTries.Resolve(trial, succeeded, id => events?.ById(id) is not null);
        };

        Runner.ResolveWhoPays = (toll, chose) =>
        {
            if (Party.Active is not { } payer)
            {
                return default;
            }

            var outcome = EventWhoPays.Resolve(toll, chose, payer, Party,
                                               id => events?.ById(id) is not null);
            Message = outcome.Result switch
            {
                WhoPaysResult.Paid => $"{payer.Name} pays.",
                WhoPaysResult.CannotPay => $"{payer.Name} cannot pay.",
                _ => string.Empty,
            };

            return outcome;
        };

        // Both NPC events gate on the record's kind, so a design character left at the
        // player-character type is invisible to them.
        Runner.ApplyAddNpc = add =>
        {
            var seated = EventNpc.Add(add, Party, FindDesignCharacter, Money,
                                      EventNpc.MaxPartyMembers(design.Globals.MaxPartyMaxPcs));

            Message = seated.Result switch
            {
                AddNpcResult.Joined => $"{seated.Joined!.Name} joins the party.",
                AddNpcResult.PartyFull => "The party is already full.",
                _ => string.Empty,
            };
        };

        Runner.ApplyRemoveNpc = remove =>
        {
            var left = EventNpc.Remove(remove, Party);
            Message = left.Removed ? $"{left.Member!.Name} leaves the party." : string.Empty;
        };

        // There is no vault in this port, so MoneyForVault is reported and discarded -- the goods
        // are still taken either way, which is what the party notices.
        Runner.ApplyTakeItems = take =>
        {
            var taken = EventTakeItems.Apply(take, Party, sides => Dice(sides));
            int goods = taken.Items.Count + taken.Gems.Count + taken.Jewelry.Count;

            Message = goods > 0 || taken.Money > 0
                ? "The party is relieved of their goods."
                : "The party has nothing worth taking.";
        };

        // The journal accumulates on the party, not on World -- the reference serializes it inside
        // PARTY::Serialize, above the quest and special-item records.
        //
        // PreProcessText (FormattedText.cpp:823) runs once here, at collection time, so ^D freezes
        // the day the party collected the entry rather than moving when the journal is read.
        Runner.ApplyJournal = journal =>
        {
            var added = EventJournal.Apply(journal, design.Globals.Journal, Party, ExpandText);
            Message = added.Added ? "The party records what they have learned." : string.Empty;
        };

        // No IAudioBackend is wired to the engine yet, so the queue is computed and discarded --
        // which still lets the event chain instead of naming itself. An adapter onto
        // StopQueue/QueueSound/PlayQueue is what turns this audible.
        Runner.ApplySound = sound => EventSound.Play(sound, audio: null);

        Runner.ApplyHeal = heal =>
        {
            var healed = EventHeal.Apply(heal, Party, sides => Dice(sides));
            Message = healed.HitPointsRestored > 0 || healed.CursesLifted > 0
                ? $"The party is restored."
                : "Nothing happens.";
        };

        if (startAtMenu)
        {
            BeginStartMenu();
        }
        else
        {
            EnsureAdventureMenu();
        }
    }

    /// <summary>
    /// Starts a fresh game through the real Start → party menu flow, with an empty party.
    /// </summary>
    /// <remarks>
    /// The ordinary constructor keeps its historical auto-seeded party so tests that exercise
    /// gameplay directly stay concise; the player-facing application uses this factory.
    /// </remarks>
    public static Game StartNew(LoadedDesign design, int width = 640, int height = 480,
                                int levelIndex = 0) =>
        new(design, width, height, levelIndex, startAtMenu: true);

    /// <summary>Alias for <see cref="StartNew"/>.</summary>
    public static Game NewGame(LoadedDesign design, int width = 640, int height = 480,
                               int levelIndex = 0) =>
        StartNew(design, width, height, levelIndex);

    private void BeginStartMenu()
    {
        if (design.Font(design.RequestedFontHeight) is not { } font)
        {
            return;
        }

        EnsurePresentation(font);
        Runner.BeginStartMenu(font, TextBox!, Anchors);
    }

    /// <summary>
    /// Opens a level and hangs everything that depends on it off this game
    /// (<c>LoadLevel</c>, <c>Level.cpp:2210</c>).
    /// </summary>
    /// <returns>False when the level could not be read, leaving the current one in place.</returns>
    /// <remarks>
    /// <para>
    /// <b>It does not move the party.</b> The reference's callers stash the position before
    /// calling and put it back afterwards, so where the party ends up is always the caller's
    /// decision — a savegame's stored square, or a teleporter's destination, never the level's own
    /// idea of a start.
    /// </para>
    /// <para>
    /// <b>A failure leaves the game on the level it was already on.</b> <c>LoadLevel</c> assigns
    /// <c>globalData.currLevel</c> only inside its success branch, and its callers set
    /// <c>miscError = LevelLoadError</c> rather than proceeding.
    /// </para>
    /// <para>
    /// <b>The map-only read is the fallback</b> for a level whose events cannot all be decoded:
    /// movement needs the grid and nothing else, so a level that will not decode fully still walks.
    /// </para>
    /// </remarks>
    public bool LoadLevel(int levelIndex)
    {
        // By NUMBER, not by position in the directory listing. A level file is named for its
        // index plus one and a design may skip numbers -- Case.dsn runs 001-004, 011-013, 016,
        // 018, 255 -- so the two agree only on a design with no gaps. LevelIndex is the number
        // everywhere else in this class, including the LEVEL_INFO key, so it has to be one here.
        var level = design.LevelNumbered(levelIndex);
        var map = level is not null
            ? new Map(level.Width, level.Height, level.Cells)
            : design.MapNumbered(levelIndex);

        if (map is null)
        {
            return false;
        }

        LevelIndex = levelIndex;
        Map = map;
        zones = level?.Zones;

        if (level is not null)
        {
            events = new EventLookup(level.Events);
            resolver = new WallResolver(
                map, level.WallSets,
                overrides: LevelOverrides(levelIndex),
                useWallIndex: GlobalAslHas("UseWallIndex"),
                useDoorAndOverlayIndex: GlobalAslHas("UseDoorAndOverlayIndex"));
            wallFormats = WallFormatReader.ReadAll(design.Config);
            wallSets = level.WallSets;
        }
        else
        {
            // Nothing from the old level may survive onto the new one: an event lookup or a wall
            // resolver built against a different grid answers confidently and wrongly.
            events = null;
            resolver = null;
            wallFormats = [];
            wallSets = null;
        }

        return true;
    }

    private EventLookup? events;    private WallResolver? resolver;
    private IReadOnlyList<WallFormat> wallFormats = [];

    /// <summary>The current level's grid, or null when it could not be read.</summary>
    public Map? Map { get; private set; }

    /// <summary>Resolves viewport slots to wall art, when the level's wall sets were readable.</summary>
    public WallResolver? Walls => resolver;

    /// <summary>The level's events, when it was readable past its event list.</summary>
    public EventLookup? Events => events;

    /// <summary>The event the party is standing on, or null.</summary>
    public IGameEvent? CurrentEvent { get; private set; }

    public int X { get; private set; }

    public int Y { get; private set; }

    public Facing Facing { get; private set; }

    /// <summary>The design this game is running, for a host that needs its databases.</summary>
    public LoadedDesign Design => design;

    /// <summary>Game time in minutes, which <c>GLOBAL_STATS::startTime</c> seeds.</summary>
    public int Minutes { get; private set; }

    // ---- what a script may change -----------------------------------------------------------------

    /// <summary>Sets the clock outright, as <c>$SET_PARTY_TIME</c> and its three fields do.</summary>
    public void SetMinutes(int minutes) => Minutes = minutes;

    /// <summary>Turns the party, as <c>$SET_PARTY_FACING</c> does.</summary>
    public void SetFacing(Facing facing) => Facing = facing;

    /// <summary>
    /// Where <c>$SET_PARTY_XY</c> asked the party to go, or null.
    /// </summary>
    /// <remarks>
    /// <b>Queued rather than done, as the reference queues it.</b> It posts
    /// <c>TASKMSG_SetPartyXY</c> and the move happens when the task queue next runs; the callers
    /// that care test <c>setPartyXY_x &gt;= 0</c> afterwards to see whether a script moved the
    /// party out from under them. This port has no task queue, so the request is recorded and the
    /// same test is available to whoever asked.
    /// </remarks>
    public (int X, int Y)? RequestedPartyMove { get; private set; }

    /// <inheritdoc cref="RequestedPartyMove"/>
    public void QueuePartyMove(int x, int y) => RequestedPartyMove = (x, y);

    /// <summary>Takes the queued move, clearing it.</summary>
    public (int X, int Y)? TakeRequestedPartyMove()
    {
        var move = RequestedPartyMove;
        RequestedPartyMove = null;
        return move;
    }

    // ---- FIX -----------------------------------------------------------------------------------

    /// <summary>
    /// The design's global fix spell book (<c>globalData.fixSpellBook</c>) — what FIX may cast.
    /// </summary>
    public IReadOnlyList<string> FixSpellBook =>
        [.. (design.Globals.FixSpellBook?.Spells ?? []).Select(s => s.SpellId)];

    private int activeSpellKey;

    /// <summary><c>activeSpellList.GetNextKey()</c>. Keys start at 1, never 0.</summary>
    private int NextActiveSpellKey() => ++activeSpellKey;

    /// <summary>
    /// Whether a character's own <c>CanCastSpells</c> hook says no (<c>Char.cpp:7987</c>).
    /// </summary>
    /// <remarks>
    /// <b>Only the character's own abilities are consulted here.</b> The reference also tries the
    /// combatant's and the class's — but the class arm is tested with <c>if (!RunClassScripts(…))</c>
    /// on a <c>CString</c>, whose buffer is never null, so that branch is dead; see
    /// <see cref="SpellPermissions.CanCast"/>. The combatant's is a fight's business.
    /// </remarks>
    /// <summary>
    /// The design's <c>IS_BASECLASS_ALLOWED</c> hook over a class's baseclasses
    /// (<c>class.cpp:8785</c>).
    /// </summary>
    /// <remarks>
    /// The hook runs once per baseclass with the race and gender in slots 6 and 5. An answer
    /// beginning with <c>N</c> removes the class; an empty answer is no opinion, so a design
    /// with no script behaves exactly as before.
    /// </remarks>
    private bool ClassAllowedByScript(ClassRecord classRecord, string? raceId, Gender gender)
    {
        if (raceId is null || design.Baseclasses is null)
        {
            return true;
        }

        foreach (string id in classRecord.Baseclasses)
        {
            if (!design.Baseclasses.TryGetValue(id, out var baseclass))
            {
                continue;
            }

            ScriptHost.SetHookParam(5, gender == Gender.Male ? "M" : "F");
            ScriptHost.SetHookParam(6, raceId);

            using var frame = ScriptHost.Context.Push();
            ScriptHost.Context.Set(GpdlContext.Class, classRecord.Name);

            string answer = SpecabScripts.Run(baseclass.SpecialAbilities, "IsBaseclassAllowed",
                                              Scripts, ScriptHost, ScriptCallbacks.RunAll);
            if (answer.Length > 0 && answer[0] == 'N')
            {
                return false;
            }
        }

        return true;
    }

    private bool DeniedByScript(Character who)
    {
        ScriptHost.SetHookParam(GpdlHookParameters.ResultSlot, string.Empty);

        // The reference declares a SCRIPT_CONTEXT on the stack and sets the character on it, so
        // the script may reach itself with $CombatantContext(). A frame is per-call and inherits
        // nothing, which is why it is opened here rather than once.
        using var frame = ScriptHost.Context.Push();
        ScriptHost.Context.Set(GpdlContext.Combatant, who.CharacterId);

        return SpecabScripts.Run(who.Record.SpecialAbilities, "CanCastSpells", Scripts,
                                 ScriptHost, ScriptCallbacks.RunAll)
                            .StartsWith('N');
    }

    /// <summary>
    /// Whether a character wants a fix spell — the spell's <c>FIX_CHARACTER</c> hook, over the
    /// engine's own answer (<c>Party.cpp:3787</c>).
    /// </summary>
    /// <remarks>
    /// <b>The hook overrides the default rather than supplying it.</b> Hook parameter 0 is seeded
    /// with the engine's answer before the scripts run, and a design with no such script gets it
    /// back untouched — see <see cref="FixSpells.WantsFixing"/>. Parameter 5 carries which service
    /// asked, for a spell that behaves differently in a camp and in a temple.
    /// </remarks>
    private bool WantsFixing(string spellId, Character who, FixEnvironment where)
    {
        if (design.Spell(spellId) is not { } spell)
        {
            return FixSpells.WantsFixing(who);
        }

        ScriptHost.SetHookParam(GpdlHookParameters.ResultSlot,
                                FixSpells.WantsFixing(who) ? "1" : "");
        ScriptHost.SetHookParam(5, FixSpells.Where(where));

        // RandomTarget sets the spell and the candidate on its context, so the script can ask who
        // it is being offered to.
        using var frame = ScriptHost.Context.Push();
        ScriptHost.Context.Set(GpdlContext.Target, who.CharacterId);

        string answer = SpecabScripts.Run(spell.SpecialAbilities, "FIX_CHARACTER", Scripts,
                                          ScriptHost, ScriptCallbacks.RunAll);

        return answer.Length > 0 && answer != "0";
    }

    private Character? templeBishop;

    /// <summary>
    /// The temple's caster, built on first use (<c>Party.cpp:3898</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The reference synthesises a whole character</b>: a chaotic-neutral human
    /// "Cleric/Magic User" named <c>@TempleBishop</c> with 18s across the board, run through
    /// <c>generateNewCharacter</c>, given a copy of the fix spell book, and added to the design's
    /// NPC list — then removed again when FIX finishes. The same one the temple's cast list uses.
    /// </para>
    /// <para>
    /// <b>What matters here is only that it exists and is not the party's.</b> The temple's arm of
    /// <see cref="FixSpells"/> never consults the caster's book — it casts free of charge — so the
    /// abilities the reference so carefully sets are never read on this path. Built as a bare
    /// character rather than a fake of one, and kept rather than added to the roster, so nothing
    /// can see it.
    /// </para>
    /// </remarks>
    private Character? TempleBishop()
    {
        templeBishop ??= new Character(
            new CharacterRecord(
                0, 0, (byte)CombatantKind.Npc, "Human", 0, "Cleric/Magic User", 0, 0, 0, "", 0,
                "@TempleBishop", "@TempleBishop",
                0, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0, 0, 0, new AbilityScores(18, 0, 18, 18, 18, 18, 18),
                0, 0, 0, 0, 0, 0, [], [], [], 0, 0, 0, null, 0,
                null, 0, 0, 0, 0, 0, "", 0, "",
                design.Globals.FixSpellBook ?? new SpellBook(0, []), 0, 0, [], [],
                new PicRecord(0, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
                new ItemList([], new ReadyItems([])),
                new SpecabBlock([], [], []), []),
            Money);

        return templeBishop;
    }

    public int Steps { get; private set; }

    public bool Running { get; private set; } = true;

    /// <summary>The last message drawn in the text box.</summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>
    /// <see cref="Message"/> wrapped to the text box, with paging state.
    /// </summary>
    /// <remarks>
    /// Built lazily on the first draw after <see cref="Message"/> changes rather than at every
    /// assignment site, since wrapping needs the font and the font needs the design loaded. Public
    /// so a test — or, later, the input handler that pages long event text — can drive it without
    /// going through the renderer.
    /// </remarks>
    public TextDisplayData MessageBox { get; } = new();

    /// <summary>The text box, once a font has been resolved to narrow it against.</summary>
    public TextBoxMetrics? TextBox { get; private set; }

    private string wrappedMessage = string.Empty;
    private int wrappedWidth = -1;

    /// <summary>Which level is loaded.</summary>
    public int LevelIndex { get; private set; }

    /// <summary>
    /// What is lying on the floor of each level, keyed by level index.
    /// </summary>
    /// <remarks>
    /// <b>Lazy and mutable.</b> A level starts with the design's <c>CELL_LEVEL_CONTENTS</c>; DROP
    /// adds to a copy held here, and the savegame projection writes the copy. Clearing a level
    /// reload does not clear the cache — a drop on the level you are standing on must survive a
    /// teleport away and back.
    /// </remarks>
    private readonly Dictionary<int, CellLevelContents> floorContents = [];

    /// <summary>The floor contents of one level, seeded from the design on first use.</summary>
    public CellLevelContents FloorContents(int levelIndex)
    {
        if (!floorContents.TryGetValue(levelIndex, out var contents))
        {
            contents = design.Globals.Levels?.Levels.TryGetValue((uint)levelIndex, out var stats)
                       == true
                ? stats.Contents ?? new CellLevelContents([])
                : new CellLevelContents([]);

            floorContents[levelIndex] = contents;
        }

        return contents;
    }

    /// <summary>Puts a dropped item on the current square.</summary>
    /// <remarks>
    /// The runner owns the inventory list; this owns the map. A drop is the whole stack, matching
    /// the reference's <c>delCharacterItem(charIndex, GetItemQty)</c>.
    /// </remarks>
    public void DropItemOnFloor(ItemInstance item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var contents = CellContents.Add(FloorContents(LevelIndex), X, Y, ToCellItem(item));
        floorContents[LevelIndex] = contents;
    }

    private static CellItem ToCellItem(ItemInstance item) =>
        new(item.ItemId, item.Charges, item.Quantity, item.Identified, item.Paid,
            Type: 0, Cursed: item.Cursed);

    /// <summary>The adventuring party.</summary>
    /// <remarks>
    /// <b>Seeded from the design's pre-generated characters, which is not how a game starts.</b>
    /// The engine builds a party from the "add character" flow or restores one from a savegame;
    /// taking the first few of <c>GLOBAL_STATS::Characters</c> is a stand-in so the trigger
    /// conditions and the roster have something real to read. It is real data — the same records a
    /// savegame carries — placed by a rule the original does not have.
    /// </remarks>
    public Party Party { get; }

    /// <summary>Where saved games live — <c>Saves</c> beside the design (<c>rte.SaveDir</c>).</summary>
    public string SaveDirectory { get; set; }

    /// <summary>
    /// The game as a logic block's terminals and actions see it — see
    /// <see cref="GameLogicBlockHost"/>.
    /// </summary>
    public GameLogicBlockHost? LogicBlockHost { get; private set; }

    /// <summary>Which events have already fired (<c>party.eventFlags</c>).</summary>
    /// <remarks>
    /// Lives on the game rather than the party because it survives the party being rearranged,
    /// and because the savegame writes it beside the party rather than inside it.
    /// </remarks>
    public EventTriggerFlags TriggerFlags { get; private set; } = new();

    /// <summary>Which squares the party has stood on (<c>party.visitData</c>).</summary>
    public VisitedCells Visited { get; private set; } = new();

    /// <summary>Which blockages the party has got past (<c>party.blockageData</c>).</summary>
    public BlockageClearances Clearances { get; private set; } = new();

    /// <summary>The fifteen global vaults (<c>globalData.vault</c>).</summary>
    public GlobalVaults Vaults { get; private set; }

    /// <summary>
    /// Puts a saved game back over this one (<c>serializeGame(FALSE, …)</c>'s tail,
    /// <c>RunEvent.cpp:5591</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The party is replaced, not merged.</b> A loaded save's characters are the party, and
    /// the members standing here are dropped — which is what makes loading from inside a game
    /// behave the same as loading from the start menu.
    /// </para>
    /// <para>
    /// <b>The level is not reloaded.</b> The reference calls <c>LoadLevel</c> and rebuilds the
    /// map, the event list and the music; this restores the party's position and the world's
    /// state onto whatever level is already open. A save from a different level therefore lands
    /// the party at the right coordinates on the wrong map, which is why
    /// <see cref="Game.LevelIndex"/> is reported back rather than silently ignored — the caller
    /// is the one that can open a level.
    /// </para>
    /// </remarks>
    /// <summary>
    /// Applies the roster's marks: marked characters join, unmarked ones leave.
    /// </summary>
    /// <remarks>
    /// <b>Both directions, in one pass over the roster.</b> The reference walks the whole list on
    /// EXIT and adds or removes each entry according to its mark, so unstarring someone already in
    /// the party is how you drop them from this screen — REMOVE CHARACTER is a second way to do
    /// the same thing, not the only one.
    /// </remarks>
    private void ApplyRoster(CharacterRoster roster)
    {
        ArgumentNullException.ThrowIfNull(roster);

        foreach (var entry in roster.Entries)
        {
            int seated = IndexOfMember(entry.Name);

            if (entry.InParty && seated < 0)
            {
                if (Party.Count < Party.MaxMembers && RecordFor(entry) is { } record)
                {
                    Party.Add(new Character(record, Money));
                }
            }
            else if (!entry.InParty && seated >= 0)
            {
                Party.RemoveAt(seated);
            }
        }

        Party.ActiveCharacter = Math.Clamp(Party.ActiveCharacter, 0, Math.Max(Party.Count - 1, 0));
    }

    /// <summary>The record behind a roster entry, or null when its file cannot be read.</summary>
    private CharacterRecord? RecordFor(RosterEntry entry)
    {
        if (entry.Source is RosterSource.PreGenerated)
        {
            return entry.DesignIndex >= 0 && entry.DesignIndex < design.Globals.Characters.Count
                ? design.Globals.Characters[entry.DesignIndex]
                : null;
        }

        try
        {
            return entry.Path is not null ? CharacterFileReader.Read(entry.Path).Character : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException)
        {
            Message = $"[{entry.Name} could not be read: {e.Message}]";
            return null;
        }
    }

    private int IndexOfMember(string name)
    {
        for (int i = 0; i < Party.Count; i++)
        {
            if (string.Equals(Party.Members[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Answers REMOVE or DELETE (<c>RunEvent.cpp:2407</c>).
    /// </summary>
    /// <remarks>
    /// <b>DELETE removes the file as well as the seat</b> (<c>purgeCharacter</c>,
    /// <c>Party.cpp:2099</c>) — and it is the only irreversible thing on the party menu, which is
    /// why it is the only one that asks twice over. A character with no name is left alone, as the
    /// reference leaves it: there is no file to name.
    /// </remarks>
    private void ApplyPartyConfirm(EventRunner.PartyConfirm what)
    {
        if (Party.Active is not { } who)
        {
            return;
        }

        int index = Party.ActiveCharacter;

        if (what is EventRunner.PartyConfirm.Delete && !string.IsNullOrEmpty(who.Name))
        {
            // GetType() masks the in-party flag off before comparing (Char.h:985), and the
            // kind for an NPC is 2 -- 1 is CHAR_TYPE, which would put the prefix on every
            // player character and leave it off every NPC.
            string prefix = EventNpc.KindOf(who.Record) == EventNpc.NpcType
                ? CharacterRoster.NpcFilePrefix
                : "";
            string path = Path.Combine(SaveDirectory, $"{prefix}{who.Name}.chr");

            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Message = $"[{who.Name}'s file could not be deleted: {e.Message}]";
            }
        }

        if (what is EventRunner.PartyConfirm.Remove or EventRunner.PartyConfirm.Delete)
        {
            Party.RemoveAt(index);
            Party.ActiveCharacter = Math.Clamp(Party.ActiveCharacter, 0,
                                               Math.Max(Party.Count - 1, 0));
        }
    }

    /// <summary>
    /// A fresh hit-point seed (<c>hitpointSeed = randomMT()</c>, <c>Char.cpp:4419</c>).
    /// </summary>
    /// <remarks>
    /// Stored on the character so a re-roll of its ability scores replays the same dice — see
    /// <see cref="LittleRandom"/>. Fresh per character and never reused.
    /// </remarks>
    private uint HitPointSeed() => (uint)Dice(int.MaxValue);

    /// <summary>
    /// <c>START_AGE</c>, from config (<c>Globals.cpp:2797</c>).
    /// </summary>
    private int StartAge =>
        design.Config.TryGetInts("START_AGE", out int[] values, count: 1, consume: false)
        && values.Length > 0
            ? Math.Max(1, values[0])
            : RolledCharacter.DefaultStartAge;

    private readonly RestClock restClock = new();

    /// <summary>What the last cycle of game time did, for the screen and for tests.</summary>
    public TimePassed? LastTimePassed { get; private set; }

    /// <summary>
    /// Whether the day counter turned over during the minutes just added.
    /// </summary>
    /// <remarks>
    /// <b>"New day" means the counter incremented, not that a day has passed</b> — the reference
    /// says so beside its own test (<c>Party.cpp:4079</c>). A party that rests from 23:00 to
    /// 01:00 has crossed a day boundary on two hours' sleep.
    /// </remarks>
    private bool NewDayCrossed(int minutes) =>
        (Minutes - minutes) / RestClock.MinutesPerDay != Minutes / RestClock.MinutesPerDay;

    /// <summary>
    /// How long this character needs to memorise everything it has selected
    /// (<c>CHARACTER::CalcRestTime</c>, <c>Char.cpp:11295</c>).
    /// </summary>
    private static int RestTimeFor(Character who) =>
        who.Book.RestTimeNeeded(e => SpellListEntry.MemorizeMinutes(e.Level));

    /// <summary>
    /// Which purse a donation comes out of.
    /// </summary>
    /// <remarks>
    /// <b>Pooled money is the party's to give; otherwise it comes out of one character's own.</b>
    /// The reference asks <c>party.GetPoolGoldValue()</c> or
    /// <c>GetActiveChar(this).poolCharacterGold()</c> for the ceiling and then charges the active
    /// character either way — this charges whichever purse it measured, so the two agree.
    /// </remarks>
    private Purse DonatingPurse() =>
        Party.MoneyPooled != 0 ? Party.Pooled : Party.Active?.Purse ?? Party.Pooled;

    /// <summary>A spell's school and level, from the design's table.</summary>
    private (string School, int Level)? SchoolAndLevelOf(string spellId) =>
        design.Spell(spellId) is { } spell ? (spell.SchoolId, spell.Level) : null;

    /// <summary>
    /// What this character may cast, folded across the baseclasses it holds
    /// (<c>UpdateSpellAbility</c>).
    /// </summary>
    private Dictionary<string, SchoolAbility> SchoolAbilitiesOf(Character who)
    {
        var abilities = new Dictionary<string, SchoolAbility>(StringComparer.OrdinalIgnoreCase);

        foreach (var progress in who.Baseclasses)
        {
            if (design.Baseclasses?.GetValueOrDefault(progress.BaseclassId) is { } baseclass)
            {
                SpellAbility.Fold(abilities, baseclass, progress.CurrentLevel,
                                  name => AbilityScoreOf(who, name));
            }
        }

        return abilities;
    }

    /// <summary>One of a character's six scores, by the name a baseclass's prime ability uses.</summary>
    private static int AbilityScoreOf(Character who, string name) =>
        Array.IndexOf(RolledCharacter.AbilityNames, name) switch
        {
            0 => who.Abilities.Strength,
            1 => who.Abilities.Intelligence,
            2 => who.Abilities.Wisdom,
            3 => who.Abilities.Dexterity,
            4 => who.Abilities.Constitution,
            5 => who.Abilities.Charisma,
            _ => 0,
        };

    /// <summary>What the zone under the party permits (<c>RunEvent.cpp:9197</c>).</summary>
    private EventRunner.ZoneRules ZoneHere()
    {
        if (zones is null || Map is null)
        {
            return new EventRunner.ZoneRules(true, true);
        }

        int index = Map.At(X, Y)?.Zone ?? 0;
        if (index < 0 || index >= zones.Zones.Count)
        {
            return new EventRunner.ZoneRules(true, true);
        }

        var zone = zones.Zones[index];
        return new EventRunner.ZoneRules(zone.AllowMagic != 0, zone.Rest.AllowResting != 0);
    }

    /// <summary>
    /// Minutes counted toward each zone's rest-event check
    /// (<c>restEvent.prevMinChecked</c>, <c>Level.cpp:1758</c>).
    /// </summary>
    /// <remarks>
    /// <b>Per zone rather than per party.</b> The counter lives on the zone, so resting in one
    /// corner of a level does not bring on an event waiting in another.
    /// </remarks>
    private readonly int[] restEventMinutes = new int[EventTriggerFlags.ZoneCount];

    /// <summary>
    /// Whether this minute of rest is interrupted, and by what
    /// (<c>LEVEL::haveRestEvent</c>, <c>Level.cpp:1979</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The check is not per minute; the counter is.</b> Every minute adds to the zone's
    /// tally, and only once it reaches <c>everyMin</c> is a d100 rolled against
    /// <c>chance</c> — so a zone set to check hourly rolls once an hour however long the party
    /// rests.
    /// </para>
    /// <para>
    /// <b>The tally resets when it is checked, not when it fires.</b> A roll that misses still
    /// starts the interval again.
    /// </para>
    /// </remarks>
    private uint RestEventThisMinute()
    {
        if (zones is null || Map is null)
        {
            return 0;
        }

        int zone = Map.At(X, Y)?.Zone ?? 0;
        if (zone < 0 || zone >= zones.Zones.Count || zone >= restEventMinutes.Length)
        {
            return 0;
        }

        var rest = zones.Zones[zone].Rest;

        // IncRestEventTime only counts for a zone that has an event to fire.
        if (rest.Event == 0 || events?.ById(rest.Event) is null
            || rest.EveryMinutes <= 0 || rest.Chance <= 0)
        {
            return 0;
        }

        restEventMinutes[zone]++;

        if (restEventMinutes[zone] < rest.EveryMinutes)
        {
            return 0;
        }

        restEventMinutes[zone] = 0;
        return Dice(100) <= rest.Chance ? rest.Event : 0;
    }

    /// <summary>
    /// What the active party member could change class to.
    /// </summary>
    /// <remarks>
    /// <b>Empty for every shipped design, and correctly so.</b> The decision is two script hooks
    /// on the classes themselves (<see cref="ClassChange"/>), and a class with no such script
    /// refuses — so until the scripting phase lands, <see cref="ClassChange.NoScripts"/> is not a
    /// placeholder but the engine's own answer.
    /// </remarks>
    private IReadOnlyList<string> ClassChangesForActiveMember()
    {
        if (Party.Active is not { } who || design.Classes is not { } classes)
        {
            return [];
        }

        return ClassChange.Options(who, design.Races?.GetValueOrDefault(who.Race),
                                   classes.Keys, ClassChange.NoScripts, out _);
    }

    private void ChangeActiveMemberClass(string classId)
    {
        if (Party.Active is not { } who)
        {
            return;
        }

        var record = design.Classes?.GetValueOrDefault(classId);
        ClassChange.Apply(who, classId, record?.Baseclasses ?? []);
    }

    /// <summary>
    /// The class's range for one ability, tightest across its baseclasses.
    /// </summary>
    private AbilityLimits LimitsFor(string? classId, string ability)
    {
        if (design.Classes?.GetValueOrDefault(classId ?? "") is not { } record)
        {
            return AbilityLimits.UnknownClass;
        }

        return AbilityLimits.Combine(record.Baseclasses.Select(id => RequirementFor(id, ability)));
    }

    /// <summary>
    /// One baseclass's requirement for one ability, or null when it has none.
    /// </summary>
    /// <remarks>
    /// <b>A baseclass the design does not have is null too</b>, and null means the default 3–18
    /// rather than "skip this baseclass" — see <see cref="AbilityLimits.Combine"/>.
    /// </remarks>
    private AbilityLimits? RequirementFor(string baseclassId, string ability)
    {
        if (design.Baseclasses?.GetValueOrDefault(baseclassId) is not { } baseclass)
        {
            return null;
        }

        var requirement = baseclass.AbilityRequirements.FirstOrDefault(
            r => string.Equals(r.AbilityId, ability, StringComparison.OrdinalIgnoreCase));

        return requirement is null
            ? null
            : new AbilityLimits(requirement.Min, requirement.MinMod,
                                requirement.Max, requirement.MaxMod);
    }

    /// <summary>
    /// <c>UpdateStats</c>'s clamps: the race's limits, then the class's
    /// (<c>Char.cpp:4451</c>).
    /// </summary>
    /// <remarks>
    /// <b>The race runs first</b>, so where the two disagree the class has the last word on a
    /// score the race already moved.
    /// </remarks>
    private AbilityScores Clamp(string? raceId, string? classId, AbilityScores scores)
    {
        var race = design.Races?.GetValueOrDefault(raceId ?? "");

        int Bound(string ability, int score)
        {
            if (race is not null)
            {
                var requirement = race.AbilityRequirements.FirstOrDefault(
                    r => string.Equals(r.AbilityId, ability, StringComparison.OrdinalIgnoreCase));

                if (requirement is not null)
                {
                    score = Math.Clamp(score, requirement.Min, requirement.Max);
                }
            }

            var limits = LimitsFor(classId, ability);
            return Math.Clamp(score, limits.Min, limits.Max);
        }

        return new AbilityScores(
            Bound(RolledCharacter.AbilityNames[0], scores.Strength),
            scores.StrengthMod,
            Bound(RolledCharacter.AbilityNames[1], scores.Intelligence),
            Bound(RolledCharacter.AbilityNames[2], scores.Wisdom),
            Bound(RolledCharacter.AbilityNames[3], scores.Dexterity),
            Bound(RolledCharacter.AbilityNames[4], scores.Constitution),
            Bound(RolledCharacter.AbilityNames[5], scores.Charisma));
    }

    /// <summary>The class's exceptional-strength dice, for a score that reaches 18.</summary>
    private int? StrengthDice(string? classId, bool male)
    {
        var record = design.Classes?.GetValueOrDefault(classId ?? "");
        return NewCharacter.Roll(record?.StrengthBonusDice,
                                 (count, sides) => DiceExpression.Roll(count, sides, Dice),
                                 male, out _);
    }

    /// <summary>
    /// The stats screen over the character being made, rolling it if that has not happened yet.
    /// </summary>
    /// <remarks>
    /// <b>The roll belongs to the alignment step</b> (<c>RunEvent.cpp:3937</c>); this is the first
    /// place after it that needs the result, and a failed roll aborts the wizard there rather
    /// than here.
    /// </remarks>
    private StatsScreen? StatsForCreation(CharacterCreation made)
    {
        ArgumentNullException.ThrowIfNull(made);

        int Roll(int count, int sides) => DiceExpression.Roll(count, sides, Dice);

        made.Generated(RolledCharacter.Roll(made, design, Roll, HitPointSeed(), StartAge));

        if (made.Rolled is not { } rolled)
        {
            return null;
        }

        return new StatsScreen(
            rolled.Abilities, rolled.MaxHitPoints,
            ability => LimitsFor(made.ClassId, ability),
            scores => Clamp(made.RaceId, made.ClassId, scores),
            () => StrengthDice(made.ClassId, made.Gender == Gender.Male),
            _ => HitPointsFor(made, Roll),
            reroll: () =>
            {
                var again = RolledCharacter.Roll(made, design, Roll, HitPointSeed(), StartAge);
                return (again.Abilities, again.MaxHitPoints);
            },
            accept: screen => made.Adjusted(screen.Scores, screen.MaxHitPoints));
    }

    /// <summary>
    /// Re-rolls a new character's hit points from its class, for a stats change.
    /// </summary>
    /// <remarks>
    /// <b>A fresh seed each time, which the reference does not do.</b> It re-runs
    /// <c>DetermineNewCharMaxHitPoints(hitpointSeed)</c> against the character's own stored seed,
    /// so its hit points are a function of the ability scores alone; here the seed is not stored
    /// on a character being made, so a stat change also re-rolls the dice. The scores are right
    /// and the total moves more than it should.
    /// </remarks>
    private int HitPointsFor(CharacterCreation made, Func<int, int, int> roll) =>
        RolledCharacter.Roll(made, design, roll, HitPointSeed(), StartAge).MaxHitPoints;

    /// <summary>
    /// The stats screen over the active party member — the party menu's MODIFY.
    /// </summary>
    /// <remarks>
    /// <b>MODIFY re-rolls; it does not re-ask.</b> <c>CHOOSESTATS_MENU_DATA(false)</c> takes the
    /// existing character and calls the same <c>generateNewCharacter</c> the generator does, so
    /// the race, gender and class it was made with are kept and everything else is thrown away.
    /// </remarks>
    private StatsScreen? StatsForActiveMember()
    {
        if (Party.Active is not { } who)
        {
            return null;
        }

        int Roll(int count, int sides) => DiceExpression.Roll(count, sides, Dice);

        var made = new CharacterCreation();
        made.Choose(who.Race);
        made.Choose(who.Gender.ToString());
        made.Choose(who.ClassId);

        return new StatsScreen(
            who.Abilities, who.MaxHitPoints,
            ability => LimitsFor(who.ClassId, ability),
            scores => Clamp(who.Race, who.ClassId, scores),
            () => StrengthDice(who.ClassId, who.Gender == Gender.Male),
            _ => RolledCharacter.Roll(made, design, Roll, HitPointSeed(), StartAge).MaxHitPoints,
            reroll: () =>
            {
                var again = RolledCharacter.Roll(made, design, Roll, HitPointSeed(), StartAge);
                return (again.Abilities, again.MaxHitPoints);
            },
            accept: screen =>
            {
                who.Abilities = screen.Scores;
                who.MaxHitPoints = screen.MaxHitPoints;
                who.HitPoints = screen.HitPoints;
            });
    }

    /// <summary>
    /// Writes a newly made character to its own <c>.chr</c>.
    /// </summary>
    /// <remarks>
    /// <b>The character is not added to the party.</b> Creating and joining are separate acts —
    /// CREATE writes the file, and ADD is what seats it, which is why a design's roster shows
    /// characters the party has never met.
    /// </remarks>
    private string? SaveCreatedCharacter(CharacterCreation made)
    {
        ArgumentNullException.ThrowIfNull(made);

        if (string.IsNullOrEmpty(made.CharacterName))
        {
            return "A character needs a name before it can be saved.";
        }

        int Roll(int count, int sides) => DiceExpression.Roll(count, sides, Dice);

        // The character was rolled at the alignment step and may have been re-rolled or had its
        // points shuffled on the stats screen since. Rolling again here would throw all of that
        // away and save a different character than the one the player accepted.
        var rolled = made.Rolled
                     ?? RolledCharacter.Roll(made, design, Roll, HitPointSeed(), StartAge);

        var classRecord = design.Classes?.GetValueOrDefault(made.ClassId ?? "");

        var record = NewCharacter.Assemble(
            made,
            rolled.Abilities,
            rolled.MaxHitPoints,
            baseclasses: NewCharacter.BaseclassRows(classRecord),
            money: NewCharacter.StartingMoney(design.Globals.StartPlatinum, design.Globals.StartGem,
                                              design.Globals.StartJewelry, Money),
            equipment: NewCharacter.StartingEquipment(classRecord),
            rolled.Age, rolled.MaxAge, rolled.Birthday);

        try
        {
            Directory.CreateDirectory(SaveDirectory);
            CharacterFileWriter.Write(Path.Combine(SaveDirectory, $"{made.CharacterName}.chr"),
                                      record);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                    or NotSupportedException)
        {
            return $"{made.CharacterName} could not be saved: {e.Message}";
        }
    }

    /// <summary>Writes the game into a slot; returns null on success or the reason it did not.</summary>
    /// <remarks>
    /// <b>The directory is created here rather than assumed.</b> A design that has never been
    /// played has no <c>Saves</c> folder, and the reference's own <c>CreateSaveDirectory</c> runs
    /// on the same path for the same reason.
    /// </remarks>
    public string? SaveToSlot(int slot)
    {
        if (!SaveSlots.IsValidIndex(slot))
        {
            return "There is no such save slot.";
        }

        if (!SaveGameProjection.CanSave(this, out string reason))
        {
            return reason;
        }

        try
        {
            Directory.CreateDirectory(SaveDirectory);
            string path = Path.Combine(SaveDirectory, SaveSlots.FileName(slot));

            using var file = File.Create(path);
            SaveGameWriter.Write(file, SaveGameProjection.From(this));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"The game could not be saved: {e.Message}";
        }
    }

    /// <summary>Reads a slot back over this game; returns null on success or the reason it did not.</summary>
    public string? LoadFromSlot(int slot)
    {
        if (!SaveSlots.IsValidIndex(slot))
        {
            return "There is no such save slot.";
        }

        string path = Path.Combine(SaveDirectory, SaveSlots.FileName(slot));
        if (!File.Exists(path))
        {
            return "There is no saved game in that slot.";
        }

        try
        {
            int level = LoadFrom(SaveGameReader.Read(path));

            if (level == LevelIndex)
            {
                return null;
            }

            // The reference stashes the party's square before LoadLevel and puts it back after,
            // so the save decides where the party stands and the level decides nothing
            // (RunEvent.cpp:5612). Same here, and for the same reason: a level load must not be
            // able to move anyone.
            int x = X, y = Y;
            var facing = Facing;

            if (!LoadLevel(level))
            {
                return $"The saved game is on level {level}, which could not be read; "
                       + "the party is still on level " + LevelIndex + ".";
            }

            X = x;
            Y = y;
            Facing = facing;
            Visited.SetVisited(LevelIndex, X, Y);

            return null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException
                                    or EndOfStreamException or NotSupportedException)
        {
            return $"That saved game could not be read: {e.Message}";
        }
    }

    /// <summary>
    /// Restores a saved game onto this one, without touching the level.
    /// </summary>
    /// <returns>The level the save was taken on, which the caller loads.</returns>
    /// <remarks>
    /// <b>The split is the reference's.</b> <c>serializeGame</c> restores the state and the
    /// caller then calls <c>LoadLevel</c> around it, stashing the party's square so the level
    /// cannot move anyone — see <see cref="LoadFromSlot"/>.
    /// </remarks>
    public int LoadFrom(SaveGame save)
    {
        ArgumentNullException.ThrowIfNull(save);

        X = save.Party.PosX;
        Y = save.Party.PosY;
        Facing = (Facing)(save.Party.Facing & 3);
        Minutes = SaveGameProjection.MinutesOf(save.Party);

        Party.Clear();
        foreach (var record in save.Characters)
        {
            Party.Add(new Character(record, Money));
        }
        Party.ActiveCharacter = Math.Clamp(save.Party.ActiveCharacter, 0,
                                           Math.Max(Party.Count - 1, 0));
        Party.MoneyPooled = save.Party.MoneyPooled;
        Party.Speed = save.Party.Speed;
        Party.Searching = save.Party.Searching != 0;
        Party.Pooled.Clear();
        Party.Pooled.Add(Purse.FromRecord(save.Pool, Money));
        Party.Attributes.CommitRestore(save.Attributes);

        World.Restore(save.Quests, save.SpecialItems, save.Keys);

        TriggerFlags = EventTriggerFlags.FromRecords(save.EventFlags);
        Visited = VisitedCells.FromRecords(save.Visited);
        Clearances = BlockageClearances.FromRecords(save.Blockages);
        Vaults = GlobalVaults.FromRecords(save.Vaults, Money);

        // The live floor and the staged combat treasure are the two tail structures the engine
        // mutates, so they are the two it restores. A level the save carries no contents for
        // falls back to the design on first use.
        floorContents.Clear();
        for (int i = 0; i < save.Tail.Levels.Count; i++)
        {
            if (save.Tail.Levels[i].Contents is { } contents)
            {
                floorContents[i] = contents;
            }
        }

        StagedCombatTreasure.Clear();
        StagedCombatTreasure.AddRange(save.Tail.CombatTreasure.Items.Items);
        StagedCombatMoney.Clear();
        StagedCombatMoney.Add(Purse.FromRecord(save.Tail.CombatTreasure.Money, Money));

        // Nothing is on screen after a load: the event stack is not saved, so there is nothing to
        // resume into. See SaveGameProjection.From.
        CurrentEvent = null;

        return save.Party.Level;
    }

    /// <summary>The design's currency.</summary>
    public MoneyRules Money { get; }

    /// <summary>Quest, special-item and key state.</summary>
    public WorldState World { get; }

    private GlobalScripts? scripts;

    /// <summary>The design's global scripts, compiled on demand.</summary>
    public GlobalScripts Scripts => scripts ??= new GlobalScripts(design.SpecialAbilities);

    private GameScriptHost? scriptHost;

    /// <summary>The host those scripts talk to.</summary>
    /// <remarks>
    /// One per game rather than per call, because the hook-parameter block lives on it and a
    /// caller leaves arguments there for the script to read.
    /// </remarks>
    public GameScriptHost ScriptHost => scriptHost ??= new GameScriptHost(this);

    /// <summary>
    /// Treasure staged by <c>COMBAT_TREASURE</c> events for the end of the fight
    /// (<c>globalData.combatTreasure</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A <c>COMBAT_TREASURE</c> is not a <c>GIVE_TREASURE_DATA</c>, despite reading into the
    /// same record.</b> It presents nothing at all — its <c>OnInitialEvent</c> resets the menu and
    /// then <i>appends</i> its items and money to this pile (<c>RunEvent.cpp:9591</c>) — where a
    /// give-treasure event opens the pickup screen. Treating the two alike, which this port did
    /// until the difference was noticed, pops a treasure screen in the middle of setting up a
    /// fight.
    /// </para>
    /// <para>
    /// <b>The post-combat path merges this pile.</b> The reference hands the pile to the combat
    /// results screen, which adds each item's <c>Experience</c> into the party's share and then
    /// clears it (<c>RunEvent.cpp:19688</c> and <c>:19842</c>). This port's <c>SettleCombat</c>
    /// merges the pile with the fallen monsters' loot and clears it; see
    /// <c>CombatAftermath.AddStaged</c>.
    /// </para>
    /// </remarks>
    public List<ItemInstance> StagedCombatTreasure { get; } = [];

    /// <summary>Money staged alongside <see cref="StagedCombatTreasure"/>.</summary>
    /// <remarks>
    /// A <see cref="Purse"/> rather than a <c>MONEY_SACK</c> so the design's own coin table
    /// decides which denominations exist; constructed with <see cref="Money"/> in the constructor.
    /// </remarks>
    public Purse StagedCombatMoney { get; }

    /// <summary>
    /// The design's global attributes, which its scripts read and write
    /// (<c>globalData.global_asl</c>).
    /// </summary>
    /// <remarks>
    /// Seeded from the design and then written by the engine — the combat results screen puts its
    /// verdict here under <see cref="AttributeList.CombatResultKey"/>, which is how a design
    /// branches on how a fight went.
    /// </remarks>
    public AttributeList Globals { get; } = new();

    /// <summary>
    /// Column offsets from the roster's left edge (<c>displayPartyNames</c>,
    /// <c>UAFWin/Disptext.cpp:1069</c>).
    /// </summary>
    /// <remarks>
    /// Fixed pixel offsets, not a proportion of anything: the header row is drawn at <c>x</c>,
    /// <c>x + 225</c> and <c>x + 300</c>, and the original's own commented-out constants
    /// (<c>displayText(500, …)</c>, <c>displayText(575, …)</c>) are those offsets added to the
    /// default name column of 275.
    /// </remarks>
    private const int ArmorClassColumn = 225;

    /// <inheritdoc cref="ArmorClassColumn"/>
    private const int HitPointColumn = 300;

    /// <summary>The hour of day the clock reads, 0–23.</summary>
    public int Hours => (Minutes / 60) % 24;

    /// <summary>The day number, counting from 1.</summary>
    public int Days => 1 + (Minutes / 1440);

    /// <summary>The event currently on screen, and its text and menu.</summary>
    public EventRunner Runner { get; } = new();

    /// <summary>Whether the startup menu is showing.</summary>
    public bool StartMenuOpen => Runner.StartMenuOpen;

    /// <summary>The seven-entry exploration command bar (AREA/CAST/VIEW/ENCAMP/SEARCH/LOOK/INVENTORY).</summary>
    public Menu AdventureMenu { get; } = new();

    /// <summary>The fight in progress, or null.</summary>
    /// <remarks>
    /// <para>
    /// Combat replaces the dungeon view entirely rather than drawing over it, so while this is
    /// non-null <see cref="Update"/> routes every key to the session and <see cref="Render"/> draws
    /// the combat map instead of the viewport. That is the same distinction the treasure screen
    /// makes (<c>UpdateSmallSprite</c> against <c>UpdateAdventureScreen</c>), which this document
    /// records under §7 Phase 4 — a full-screen event does not composite.
    /// </para>
    /// <para>
    /// The session owns the fight; this only starts it, feeds it input and clears it. See
    /// <see cref="CombatSession"/> for why it is a separate object.
    /// </para>
    /// </remarks>
    public CombatSession? Combat { get; private set; }

    /// <summary>Whether a fight is on.</summary>
    public bool InCombat => Combat is { IsActive: true };

    /// <summary>
    /// The dice combat rolls with. Replaceable so a test can make a fight deterministic.
    /// </summary>
    /// <remarks>
    /// The reference draws from the engine's shared Mersenne generator (<c>Globals.cpp:4925</c>);
    /// nothing here needs to match its sequence, only its range.
    /// </remarks>
    public Func<int, int> Dice { get; set; } =
        sides => sides <= 1 ? 1 : (int)Random.Shared.NextInt64(1, (long)sides + 1);

    /// <summary>The menu anchor points this design configures.</summary>
    public MenuAnchors Anchors { get; private set; } = MenuAnchors.Default;

    /// <summary>
    /// Resolves the text box and menu anchors from the design's config, once.
    /// </summary>
    /// <remarks>
    /// Both are needed before the first frame — an event can fire on the step that triggers it —
    /// so this cannot wait for <see cref="Render"/>, which is where the box was resolved when
    /// nothing but the message line used it.
    /// </remarks>
    private void EnsurePresentation(BitmapFont font)
    {
        var config = design.Config;

        TextBox ??= ResolveTextBox(config, font);

        if (ReferenceEquals(Anchors, MenuAnchors.Default))
        {
            Anchors = MenuAnchors.FromConfig(key =>
                config.TryGetPoint(key, out int x, out int y, consume: false) ? (x, y) : null);
        }

        BuildAdventureMenu();

        // ITEMS_PER_PAGE, defaulting to 14 (Globals.cpp:2778). No shipped design sets it, so this
        // is the default in practice -- but it is design configuration, and was a hardcoded 8.
        Runner.PageSize = config.TryGetInts("ITEMS_PER_PAGE", out int[] perPage, count: 1,
                                            consume: false)
                          && perPage.Length > 0 && perPage[0] > 0
            ? perPage[0]
            : EventRunner.DefaultPageSize;
    }

    private void BuildAdventureMenu()
    {
        if (AdventureMenu.Count > 0)
        {
            return;
        }

        AdventureMenu.Reset();
        AdventureMenu.Orientation = MenuOrientation.Horizontal;
        AdventureMenu.SetStartCoord(MenuAnchor.DefaultHorizontal, Anchors);
        AdventureMenu.UseKeyboardShortcuts = true;
        AdventureMenu.ShowSelection = false;
        foreach (var (label, shortcut) in EventRunner.AdventureMenu)
        {
            AdventureMenu.AddItem(label, shortcut);
        }
    }

    private void EnsureAdventureMenu()
    {
        if (AdventureMenu.Count > 0)
        {
            return;
        }

        if (design.Font(design.RequestedFontHeight) is { } font)
        {
            EnsurePresentation(font);
        }
        else
        {
            BuildAdventureMenu();
        }
    }

    /// <summary>Handles one input event.</summary>
    /// <returns>True when the state changed and a redraw is warranted.</returns>
    /// <remarks>
    /// <b>An active event takes every key.</b> The original's task scheduler gives the event at the
    /// top of the queue the input and the movement handler never sees it, so a party standing in a
    /// conversation cannot walk away mid-sentence. Routing movement first would let them.
    /// </remarks>
    public bool Update(InputEvent input)
    {
        if (Combat is not null)
        {
            return UpdateCombat(input);
        }

        if (Runner.IsActive)
        {
            return UpdateEvent(input);
        }

        if (TryAdventureMenuInput(input))
        {
            return true;
        }

        if (input.Kind != InputEventKind.KeyDown)
        {
            return false;
        }

        switch (input.Key)
        {
            case VirtualKey.Escape:
                Running = false;
                return true;

            case VirtualKey.Left:
                Facing = (Facing)(((int)Facing + 3) & 3);
                Message = $"Turned to face {Facing}.";
                return true;

            case VirtualKey.Right:
                Facing = (Facing)(((int)Facing + 1) & 3);
                Message = $"Turned to face {Facing}.";
                return true;

            case VirtualKey.Up:
                return Step(forward: true);

            case VirtualKey.Down:
                return Step(forward: false);

            default:
                return false;
        }
    }

    /// <summary>Adventure menu entries, zero-based.</summary>
    public const int AdventureArea = 0;
    public const int AdventureCast = 1;
    public const int AdventureView = 2;
    public const int AdventureEncamp = 3;
    public const int AdventureSearch = 4;
    public const int AdventureLook = 5;
    public const int AdventureInventory = 6;

    /// <summary>
    /// Applies a shortcut, Return, or mouse click to the exploration command bar. Arrows are left
    /// to the exploration movement handler.
    /// </summary>
    private bool TryAdventureMenuInput(InputEvent input)
    {
        bool menuEvent = input.Kind is InputEventKind.TextInput or InputEventKind.MouseDown
                         || (input.Kind == InputEventKind.KeyDown
                             && input.Key == VirtualKey.Return);
        if (!menuEvent)
        {
            return false;
        }

        EnsureAdventureMenu();
        var result = MenuInput.Handle(AdventureMenu, input);
        if (result != MenuInputResult.Accepted)
        {
            return false;
        }

        int command = AdventureMenu.ActiveItem;
        AdventureMenu.SetCurrentItem(AdventureArea);
        RunAdventureCommand(command);
        return true;
    }

    private void RunAdventureCommand(int command)
    {
        switch (command)
        {
            case AdventureArea:
                Message = "[AREA view is not implemented]";
                break;

            case AdventureCast:
                OpenAdventureScreen(Runner.OpenAdventureCast);
                break;

            case AdventureView:
                OpenAdventureScreen(Runner.OpenAdventureView);
                break;

            case AdventureEncamp:
                OpenAdventureScreen(Runner.OpenAdventureCamp);
                break;

            case AdventureSearch:
                Party.Searching = !Party.Searching;
                Message = Party.Searching ? "Searching." : "Not searching.";
                break;

            case AdventureLook:
                LookAround();
                break;

            case AdventureInventory:
                OpenAdventureScreen(Runner.OpenAdventureInventory);
                break;
        }
    }

    private void OpenAdventureScreen(
        Func<BitmapFont, TextBoxMetrics, MenuAnchors, EventStep> open)
    {
        if (design.Font(design.RequestedFontHeight) is not { } font)
        {
            Message = "[text is unavailable without a font]";
            return;
        }

        EnsurePresentation(font);
        open(font, TextBox!, Anchors);
        Message = Runner.Unimplemented ?? string.Empty;
    }

    private void LookAround()
    {
        Party.Looking = true;
        try
        {
            bool overland = design.Globals.Levels?.Levels.TryGetValue((uint)LevelIndex,
                                                                     out var stats) == true
                            && stats.Overland != 0;
            int minutes = overland
                ? design.Globals.WildernessSearchTimeDelta
                : design.Globals.DungeonSearchTimeDelta;
            if (minutes > 0)
            {
                Minutes += minutes;
            }

            var occupant = events?.FirstAt(X, Y);
            if (occupant is null || string.IsNullOrEmpty(occupant.Base.Text))
            {
                Message = Party.Count switch
                {
                    1 => "You look around...",
                    2 => "Both of you look around...",
                    _ => "The party looks around...",
                };
            }

            TriggerEvent();
        }
        finally
        {
            Party.Looking = false;
        }
    }

    /// <summary>
    /// Moves one cell, if the cell being left allows it in that direction.
    /// </summary>
    /// <remarks>
    /// Moving backwards checks the <i>opposite</i> face, not the facing one — the party walks
    /// backwards without turning, so it leaves through the wall behind it. Checking the facing
    /// direction instead would let a party reverse straight through a wall it is staring at.
    /// </remarks>
    private bool Step(bool forward, bool triggerEvents = true)
    {
        (int dx, int dy) = Facing switch
        {
            Facing.North => (0, -1),
            Facing.East => (1, 0),
            Facing.South => (0, 1),
            _ => (-1, 0),
        };

        if (!forward)
        {
            (dx, dy) = (-dx, -dy);
        }

        var direction = forward ? Facing : (Facing)(((int)Facing + 2) & 3);
        int nextX = X + dx;
        int nextY = Y + dy;

        // With no level loaded there is nothing to collide with, so movement is only bounded.
        if (Map is null)
        {
            nextX = Math.Clamp(nextX, 0, 255);
            nextY = Math.Clamp(nextY, 0, 255);
            if (nextX == X && nextY == Y)
            {
                Message = "You cannot go that way.";
                return true;
            }
        }
        else if (!Map.CanLeave(X, Y, direction))
        {
            // The blockage type is named rather than reduced to "blocked", because a locked door
            // and a wall are the same answer today and will not be once the party has keys.
            var blockage = Map.Blockage(X, Y, direction);
            Message = blockage is BlockageType.Blocked
                ? "A wall blocks your way."
                : $"The way is {blockage}.";
            return true;
        }

        // A level is a torus, not a bounded grid: walking off the east edge arrives at the west
        // (Party.cpp:1735). An earlier revision of this method reported "the map ends here"
        // instead, which is a rule the original does not have -- only walls stop a party.
        if (Map is not null)
        {
            (nextX, nextY) = Map.Wrap(nextX, nextY);
        }

        X = nextX;
        Y = nextY;
        Steps++;

        // UpdatePartyMovementData marks the square the party arrived on (RunEvent.cpp:1249) --
        // the arrival, not the departure, so the starting square needs its own mark.
        Visited.SetVisited(LevelIndex, X, Y);

        // One minute per step is this port's placeholder; the original derives it from the
        // party's speed and the zone, which is rules work rather than engine plumbing.
        Minutes++;
        Message = $"Moved {(forward ? "forward" : "back")} to ({X}, {Y}).";

        // A guided tour walks the party through squares without setting off what is on them --
        // the reference calls movePartyForward(0) rather than the ordinary move, and only fires
        // an event at the destination if the tour asks for one.
        if (triggerEvents)
        {
            TriggerEvent();
        }

        return true;
    }

    /// <summary>
    /// Runs whatever event the party has just stepped onto.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every type is recognised and named rather than ignored.</b> Silently doing nothing for an
    /// unimplemented event would be indistinguishable from a design with no event there, and the
    /// difference matters constantly while the executor is being built out.
    /// </para>
    /// <para>
    /// A suppressed event still gets its not-happened chain — that is what
    /// <see cref="EventChain"/> is for, and it is the mechanism a design uses for "if the party
    /// does not have the key, say so".
    /// </para>
    /// <para>
    /// Not ported yet: the chain that lets several events share a <i>cell</i>, distinct from the
    /// id-chaining here.
    /// </para>
    /// </remarks>
    private void TriggerEvent()
    {
        var candidate = events?.FirstAt(X, Y);
        if (candidate is null)
        {
            CurrentEvent = null;
            return;
        }

        // A spent once-only event gets no chain either -- see EventTrigger.AlreadySpent.
        if (EventTrigger.AlreadySpent(candidate.Base.Control, candidate.Base.Id, LevelIndex,
                                      TriggerFlags))
        {
            CurrentEvent = null;
            return;
        }

        // EVENT_CONTROL decides whether the event fires at all. Most conditions ask about state
        // this engine does not have yet -- inventory, quests, party composition -- and those come
        // back Unknown rather than false, so a design does not look empty when it is only
        // unevaluated.
        var verdict = EventTrigger.Evaluate(candidate.Base.Control, X, Y, Facing,
                                            party: Party, world: World, hours: Hours);
        var type = (EventTriggerType)candidate.Base.Control.EventTrigger;

        if (verdict == TriggerResult.Suppress)
        {
            CurrentEvent = null;
            Message = $"[{candidate.GetType().Name} suppressed by {type}]";
            FollowChain(EventChain.Next(candidate.Base, happened: false));
            return;
        }

        // Marked the moment the test passes, before the event draws anything -- so escaping it,
        // or chaining away from it, still counts as having happened (CProcinp.cpp:365).
        TriggerFlags.MarkHappened(LevelIndex, candidate.Base.Id);

        CurrentEvent = candidate;

        if (verdict == TriggerResult.Unknown)
        {
            Message = $"[{candidate.GetType().Name} needs {type} -- cannot evaluate yet]";
            return;
        }

        StartEvent(candidate);
    }

    /// <summary>
    /// Runs an event: executes it outright if it needs no player input, otherwise puts it on
    /// screen.
    /// </summary>
    /// <remarks>
    /// The split is the original's own — an event that never calls <c>Invalidate</c> and chains
    /// from <c>OnInitialEvent</c> is over before a frame is drawn — but here it also marks the
    /// boundary between what this port can run and what it still only names.
    /// </remarks>
    /// <summary>
    /// Starts a fight from a combat event, if there is a level to fight on.
    /// </summary>
    /// <returns>Whether combat began. False falls through to the ordinary event path.</returns>
    /// <remarks>
    /// The party's combatants are built from its characters here rather than in the session,
    /// because only <see cref="Game"/> knows what the party <i>is</i>. Everything else about the
    /// encounter comes off the event.
    /// </remarks>
    private bool StartCombat(CombatEvent combat)
    {
        if (Map is null || wallSets is null)
        {
            return false;
        }

        // A character's footprint is measured off its combat icon, same as a monster's, so the
        // art has to be resolved before the combatant is built rather than at draw time.
        var partyIcons = new Dictionary<string, (Surface Sheet, CombatantIcon Icon)>();
        var party = new List<Combatant>();

        for (int i = 0; i < Party.Members.Count; i++)
        {
            var member = Party.Members[i];
            var icon = new CombatantIcon(1, 1);

            if (member.Record.Icon is { } pic
                && CombatIcons.Load(pic.FileName, pic.NumFrames,
                                    n => design.Art(n, SurfaceKind.Icon)) is { } loaded)
            {
                icon = loaded.Icon;
                partyIcons[member.Name] = loaded;
            }

            party.Add(new Combatant(i, isFriendly: true, icon, member.Name)
            {
                Kind = CombatantKind.Character,
                HitPoints = member.HitPoints,
                MaxHitPoints = member.MaxHitPoints,
                MaxMovement = 12,
                Initiative = i + 1,
                // Party members are player-run; nothing yet reads a per-character auto flag.
                IsAuto = false,
            });
        }

        if (party.Count == 0)
        {
            // A design can trigger combat before a party exists -- an empty fight is not a fight.
            return false;
        }

        // The combat ribbon is placed from the same anchors events use, including the design's
        // separate DEFAULT_MENU_COMBAT_HORZ when it supplies one.
        if (design.Font(design.RequestedFontHeight) is { } combatFont)
        {
            EnsurePresentation(combatFont);
        }

        Combat = CombatSession.Begin(combat, Map, wallSets, X, Y, Facing, party,
                                     id => design.Monster(id), Dice,
                                     name => design.Art(name, SurfaceKind.Icon), partyIcons,
                                     id => design.Spell(id),
                                     LevelOverrides(LevelIndex),
                                     GlobalAslHas("UseWallIndex"),
                                     speed: Party.Speed,
                                     anchors: Anchors);
        Combat.ItemInfo = id => design.Item(id);
        Combat.MonsterInfo = id => design.Monster(id);
        Combat.AiScript = design.AiScript;
        Combat.SpeedChanged = speed => Party.Speed = speed;
        Combat.StartFirstTurn();
        Message = "Combat!";
        return true;
    }

    /// <summary>
    /// Advances the fight, and folds the result back into the event chain when it ends.
    /// </summary>
    /// <remarks>
    /// A fight that is waiting on the player consumes the key; otherwise it steps itself, so a
    /// caller pressing nothing still watches the monsters act. That is this port's stand-in for
    /// the reference's timed task scheduler.
    /// </remarks>
    private bool UpdateCombat(InputEvent input)
    {
        var session = Combat!;

        bool changed = session.AwaitingPlayer
            ? session.Update(input)
            : session.Update();

        Message = session.Message.Length > 0 ? session.Message : Message;

        if (!session.IsActive)
        {
            var outcome = session.Outcome;
            var finished = CurrentEvent;
            var spoils = SettleCombat(session, finished as CombatEvent);
            Combat = null;
            CurrentEvent = null;

            Message = spoils.Result switch
            {
                CombatResult.Win => spoils.Experience > 0
                    ? $"The party is victorious, and receives {spoils.Experience} "
                      + "experience points."
                    : "The party is victorious!",
                CombatResult.Flee => "The party has run away.",
                CombatResult.LoseButNeverDies => "The party has survived.",
                _ => "The party has fallen.",
            };

            uint? chain = finished is null
                ? null
                : EventChain.Next(finished.Base, outcome == CombatOutcome.PartyWon);

            // The fallen's possessions go through the ordinary treasure screen, which is what the
            // reference builds a GIVE_TREASURE_DATA for and pushes ahead of the chain.
            if (CombatAftermath.TreasureScreen(spoils, finished?.Base) is { } pile)
            {
                pendingChain = chain;
                StartEvent(pile);

                if (Runner.IsActive || pendingChain is null)
                {
                    // Either the screen is up and will release the chain when it closes, or it
                    // finished at once and Apply has already followed it.
                    return changed || !session.IsActive;
                }

                // StartEvent declined it -- with no font nothing can be presented -- so nothing
                // will ever release the chain. Follow it here instead.
                pendingChain = null;
            }

            FollowChain(chain);
        }

        return changed || !session.IsActive;
    }

    /// <summary>
    /// What a finished fight is worth (<c>COMBAT_RESULTS_MENU_DATA::OnInitialEvent</c>,
    /// <c>RunEvent.cpp:19669</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The order matters and is the reference's: clear the lingering spells, total the experience
    /// (monsters first, then the treasure's own items), share it out, then gather the treasure.
    /// An item's experience is counted from the <i>treasure</i> and added <i>before</i> the
    /// distribution, so finding a magic sword pays for the finding.
    /// </para>
    /// <para>
    /// <b>Fled party members are restored to <c>Okay</c> on the way out</b>, on both a win and a
    /// flight (<c>RunEvent.cpp:19787</c>) — otherwise a character who ran once would stay fled for
    /// the rest of the game. They are restored <i>after</i> the experience is shared, so a
    /// character who fled does not share in the fight they left.
    /// </para>
    /// </remarks>
    private CombatSpoils SettleCombat(CombatSession session, CombatEvent? combat)
    {
        session.Lingering.Clear();

        var result = CombatAftermath.ResultOf(session.Outcome, session.Combatants,
                                              partyNeverDies: combat?.PartyNeverDies != 0);

        // What a design's scripts branch on. Written with ASLF_MODIFIED, as the results screen
        // does, because this is a change during play rather than a first insertion.
        Globals.Insert(AttributeList.CombatResultKey, CombatAftermath.ResultText(result),
                       AttributeFlags.Modified);

        if (result != CombatResult.Win)
        {
            // A staged reward belongs to this fight. Clearing it here stops a lost or fled fight
            // from paying out in a later one; the reference deletes the treasure event with the
            // results screen.
            StagedCombatTreasure.Clear();
            StagedCombatMoney.Clear();
            RestoreFled();
            return new CombatSpoils(result, 0, [], []);
        }

        var (items, money) = CombatAftermath.Loot(
            session.Combatants, id => design.Item(id),
            noMonsterTreasure: combat?.NoMonsterTreasure != 0);

        // A COMBAT_TREASURE before the fight is part of the spoils, not a separate screen.
        CombatAftermath.AddStaged(items, money, StagedCombatTreasure, StagedCombatMoney);
        StagedCombatTreasure.Clear();
        StagedCombatMoney.Clear();

        int experience = CombatAftermath.ExperienceFor(
            session.Combatants, ExperienceWorth,
            partyNoExperience: combat?.PartyNoExperience != 0);

        if (combat?.PartyNoExperience == 0)
        {
            experience += CombatAftermath.ExperienceIn(items, id => design.Item(id));
        }

        CombatAftermath.Distribute(Party.Members, experience);
        RestoreFled();

        return new CombatSpoils(result, experience, items, money);
    }

    /// <summary>
    /// What one fallen combatant is worth (<c>getCharExpWorth</c>).
    /// </summary>
    /// <remarks>
    /// Read off the monster database by name, as the encounter builder placed it. A combatant with
    /// no monster record — a party member, or a name the design does not hold — is worth nothing.
    /// </remarks>
    private int ExperienceWorth(Combatant combatant) =>
        design.Monster(combatant.Name)?.ExperienceValue ?? 0;

    /// <summary>
    /// The chain to follow once a fight's treasure screen is done with.
    /// </summary>
    /// <remarks>
    /// The reference pushes the treasure event ahead of the combat event's own exit, so the chain
    /// is followed after the screen rather than instead of it (<c>RunEvent.cpp:19660</c>). Holding
    /// the destination is this port's equivalent of that push.
    /// </remarks>
    private uint? pendingChain;

    /// <summary>
    /// Walks a <c>GUIDED_TOUR</c> (<c>RunEvent.cpp:14568</c> and <c>:14652</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The tour runs to its end in one go rather than a step at a time.</b> The reference drives
    /// it from a timer — <c>TASKTIMER_GuidedTour</c> — so the player watches the party walk and a
    /// <c>Pause</c> step holds the caption on screen. This port has no task scheduler to hang that
    /// timer on (§4.4), so the walk is applied at once and only the last caption survives. Where
    /// the party ends up, which way it faces and whether the destination's event fires are all
    /// correct; the animation is not there.
    /// </para>
    /// <para>
    /// <b>An out-of-range starting square abandons the event outright.</b> No steps run, no chain
    /// is followed — the reference pops the event. Returning "did not happen" instead would send a
    /// design down its not-happened branch, which is a route it never wrote.
    /// </para>
    /// </remarks>
    private bool? RunGuidedTour(GuidedTour tour)
    {
        if (tour.UseStartLocation != 0)
        {
            int width = Map?.Width ?? 0;
            int height = Map?.Height ?? 0;

            if (!GuidedTourPath.StartIsValid(tour, width, height))
            {
                CurrentEvent = null;
                Message = $"[guided tour starts at ({tour.TourX}, {tour.TourY}), " +
                          "which is off this level]";
                return null;
            }

            X = tour.TourX;
            Y = tour.TourY;
            Facing = (Facing)(tour.Facing & 3);
        }

        string caption = string.Empty;

        foreach (var step in GuidedTourPath.Steps(tour))
        {
            switch ((TourMove)step.Step)
            {
                case TourMove.Forward:
                    Step(forward: true, triggerEvents: false);
                    break;

                case TourMove.Left:
                    Facing = (Facing)(((int)Facing + 3) & 3);
                    break;

                case TourMove.Right:
                    Facing = (Facing)(((int)Facing + 1) & 3);
                    break;

                case TourMove.Pause:
                    break;
            }

            if (step.Text.Length > 0)
            {
                caption = step.Text;
            }
        }

        Message = caption;

        // TASKMSG_ExecuteEvent: the tour can hand over to whatever sits where it stopped.
        if (tour.ExecuteEvent != 0)
        {
            TriggerEvent();
        }

        return true;
    }

    /// <summary>
    /// A character from the design's own list, by id.
    /// </summary>
    /// <remarks>
    /// Matched on <c>CharacterId</c> rather than <c>Name</c>, because that is what
    /// <c>PARTY::isNPCinParty</c> compares — and case-sensitively, since <c>CString::operator==</c>
    /// is <c>strcmp</c>. Both NPC events additionally require the record's kind to be
    /// <see cref="EventNpc.NpcType"/>, which this does not check; <see cref="EventNpc.HaveNpc"/>
    /// does.
    /// </remarks>
    private CharacterRecord? FindDesignCharacter(string characterId) =>
        design.Globals.Characters.FirstOrDefault(
            c => string.Equals(c.CharacterId, characterId, StringComparison.Ordinal));

    /// <summary>
    /// Adds a <c>COMBAT_TREASURE</c>'s contents to the pile for the end of the fight
    /// (<c>COMBAT_TREASURE::OnInitialEvent</c>, <c>RunEvent.cpp:9591</c>).
    /// </summary>
    /// <remarks>
    /// <b>Appends rather than replaces</b>, so several such events before one fight accumulate —
    /// which is how a design gives a multi-stage encounter one shared reward. Nothing clears the
    /// pile here; <c>SettleCombat</c> merges it into the spoils.
    /// </remarks>
    private void StageCombatTreasure(TreasureEvent staged)
    {
        StagedCombatTreasure.AddRange(staged.Items.Items);

        for (int i = 0; i < staged.Money.Coins.Count; i++)
        {
            if (staged.Money.Coins[i] != 0)
            {
                StagedCombatMoney.Add((ItemClass)(i + 1), staged.Money.Coins[i]);
            }
        }

        foreach (var gem in staged.Money.Gems)
        {
            StagedCombatMoney.AddGem(gem);
        }

        foreach (var piece in staged.Money.Jewelry)
        {
            StagedCombatMoney.AddJewelry(piece);
        }

        Message = string.Empty;
    }

    /// <summary>Puts anyone who ran back on their feet, as the results screen does.</summary>
    private void RestoreFled()
    {
        foreach (var member in Party.Members.Where(m => m.Status == CharacterStatus.Fled))
        {
            member.Status = CharacterStatus.Okay;
        }
    }

    /// <summary>
    /// Runs an event, as stepping onto one or chaining to one does
    /// (<c>PushEvent</c>, <c>RunEvent.cpp</c> throughout).
    /// </summary>
    /// <remarks>
    /// Public because events are not only reached by walking: a chain reaches them, and a design's
    /// scripts will too. It is also the only way to drive a fight without walking a party to it —
    /// most combat events sit at (−1, −1), meaning they are chained to rather than stepped on.
    /// </remarks>
    public void StartEvent(IGameEvent gameEvent)
    {
        ArgumentNullException.ThrowIfNull(gameEvent);

        CurrentEvent = gameEvent;

        if (gameEvent is CombatEvent combat && StartCombat(combat))
        {
            return;
        }

        // CHAIN_EVENT replaces itself with its target rather than chaining to it
        // (RunEvent.cpp:10974). The difference is real: its own chainEventHappen is never
        // consulted, and a target the level does not contain ends the run outright -- the
        // reference pops the event rather than falling through to anything.
        if (gameEvent is ChainEvent chain)
        {
            CurrentEvent = null;
            FollowChain(chain.Chain);
            return;
        }

        // FLOW_CONTROL_EVENT_DATA modifies a global and branches on it, with no presentation at
        // all. Like CHAIN_EVENT it can replace itself, so it cannot go through
        // ExecuteWithoutInput -- that path always ends by following the ordinary chain.
        // A guided tour can abandon itself outright, which ExecuteWithoutInput cannot express --
        // its bool answer always ends in a chain, and "did not happen" is a route the design
        // never wrote.
        if (gameEvent is GuidedTour tour)
        {
            CurrentEvent = null;
            if (RunGuidedTour(tour) is bool walked)
            {
                FollowChain(EventChain.Next(tour.Base, walked));
            }

            return;
        }

        if (gameEvent is FlowControlEvent flow)
        {
            CurrentEvent = null;
            var outcome = FlowControl.Run(flow, Globals, id => events?.ById(id) is not null);

            if (outcome.Stop)
            {
                Message = $"[flow control to event {flow.DestinationId}, " +
                          "which this level does not contain]";
                return;
            }

            FollowChain(outcome.GoTo ?? EventChain.Next(flow.Base, happened: true));
            return;
        }

        if (ExecuteWithoutInput(gameEvent) is bool ran)
        {
            CurrentEvent = null;
            FollowChain(EventChain.Next(gameEvent.Base, ran));
            return;
        }

        var font = design.Font(design.RequestedFontHeight);
        if (font is null)
        {
            // Nothing can be presented without a font -- a design opened with no rasteriser can
            // still be walked around, so this is a real state rather than a failure.
            Message = $"[{gameEvent.GetType().Name} here -- no font to present it with]";
            return;
        }

        EnsurePresentation(font);
        var step = Runner.Begin(gameEvent, font, TextBox!, Anchors);
        Message = Runner.Unimplemented ?? string.Empty;

        if (step.Kind != EventStepKind.Running)
        {
            Apply(step);
        }
    }

    /// <summary>
    /// Runs the event types that need no player input.
    /// </summary>
    /// <returns>
    /// Whether the event happened, or null when it is not one of these — in which case it has to be
    /// presented. The distinction matters to <see cref="EventChain"/>, which branches on it.
    /// </returns>
    /// <remarks>
    /// <b>Only the ones whose state this engine actually has.</b> <c>PassTime</c> moves a clock
    /// that exists and <c>Teleporter</c> moves a party that exists. <c>GainExperience</c>,
    /// <c>Sounds</c> and <c>FlowControl</c> are left to be named rather than run: there is no party
    /// to award experience to, no audio device wired to the engine, and no task queue for flow
    /// control to steer. Pretending otherwise would make a design look like it worked.
    /// </remarks>
    private bool? ExecuteWithoutInput(IGameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case PassTimeEvent pass:
                int minutes = (pass.Days * 24 * 60) + (pass.Hours * 60) + pass.Minutes;
                if (pass.SetTime != 0)
                {
                    // SetTime means "make it this time", not "add this much".
                    Minutes = minutes;
                }
                else
                {
                    Minutes += minutes;
                }

                Message = pass.PassSilent != 0
                    ? string.Empty
                    : $"Time passes: {pass.Days}d {pass.Hours}h {pass.Minutes}m.";
                return true;

            case TransferEvent transfer:
                return Teleport(transfer);

            // COMBAT_TREASURE reads into the same record as GIVE_TREASURE_DATA and behaves
            // nothing like it: no screen, no pickup -- it stages for the end of the fight. This
            // case must come first, because a combat treasure has SilentGiveToActiveChar of 0 and
            // would otherwise fall through to the presenter.
            case TreasureEvent staged
                when staged.Base.EventType == (int)EventType.CombatTreasure:
                StageCombatTreasure(staged);
                return true;

            // Only the silent form runs without input; the other opens a screen, so it falls
            // through to the presenter and names itself there rather than being consumed here.
            case TreasureEvent { SilentGiveToActiveChar: not 0 } treasure:
                return GiveTreasure(treasure);

            case GainExperienceEvent gain:
                return GainExperience(gain);

            // UTILITIES_EVENT_DATA presents nothing: OnInitialEvent clears the menu and OnIdle
            // does the arithmetic and chains. endPlay pushes EXIT_DATA, which is how a design
            // ends the game -- there is no other route to it.
            case UtilitiesEvent utilities:
                var outcome = Utilities.Run(utilities, World);
                if (outcome.EndsPlay)
                {
                    Running = false;
                    Message = "[the design ends play here]";
                }

                return true;

            default:
                return null;
        }
    }

    /// <summary>
    /// Hands a treasure's money to the party (<c>GIVE_TREASURE_DATA::OnInitialEvent</c>,
    /// <c>RunEvent.cpp:6541</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the silent path runs.</b> With <c>SilentGiveToActiveChar</c> set, the original hands
    /// everything to the active character and chains without drawing anything; otherwise it opens
    /// a pick-up-or-leave screen, which is a form this port does not have. The loud path is
    /// reported rather than silently taking the treasure, since a design's pacing depends on the
    /// player seeing it.
    /// </para>
    /// <para>
    /// The money goes to the party's common purse rather than to the active character's, because
    /// characters' purses are still records read off disk rather than live state. That is a
    /// difference in <i>where</i> it lands, not in how much.
    /// </para>
    /// <para>
    /// <b>The experience comes from the item database, not the carried instances</b>
    /// (<c>:6553</c>) — an instance records what it is, not what it is worth — and it goes to the
    /// <i>active character</i> rather than being shared, which is what the original does.
    /// </para>
    /// </remarks>
    private bool GiveTreasure(TreasureEvent treasure)
    {
        var pile = Purse.FromRecord(treasure.Money, Money);
        double before = Party.Pooled.Total();
        Party.Pooled.Transfer(pile);
        double gained = Party.Pooled.Total() - before;

        int experience = 0;
        int unknown = 0;
        foreach (var carried in treasure.Items.Items)
        {
            var record = design.Item(carried.ItemId);
            if (record is null)
            {
                unknown++;
                continue;
            }

            Party.Carried.Add(carried);
            experience += record.Scalars.Experience;
        }

        int awarded = Party.Active?.GiveExperience(experience) ?? 0;
        Message = Describe(gained, treasure.Items.Items.Count - unknown, unknown, awarded);
        return true;
    }

    /// <summary>
    /// Awards experience to some or all of the party (<c>GAIN_EXP_DATA</c>,
    /// <c>RunEvent.cpp:10151</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>who</c> selects between nobody, everybody, the active character, one at random, and a
    /// per-character chance roll. <b>The random case rolls 1..count and indexes count−1</b>, so the
    /// roll is 1-based and the index is not — transcribing it as a plain 0-based roll never picks
    /// the last member.
    /// </para>
    /// <para>
    /// The original re-derives each character's ready-to-train flag afterwards. That needs the
    /// baseclass experience thresholds from <c>baseclass.dat</c>, which has no reader yet, so the
    /// flag stays as the record left it and the roster's blue name is the design's own.
    /// </para>
    /// <para>
    /// This runs without input, where the original waits for Return on a screen. The award is the
    /// same; what is missing is the pause.
    /// </para>
    /// </remarks>
    private bool GainExperience(GainExperienceEvent gain)
    {
        int awarded = 0;

        switch ((PartyAffect)gain.Who)
        {
            case PartyAffect.None:
                break;

            case PartyAffect.EntireParty:
                foreach (var member in Party.Members)
                {
                    awarded += member.GiveExperience(gain.Experience);
                }

                break;

            case PartyAffect.ActiveCharacter:
                awarded += Party.Active?.GiveExperience(gain.Experience) ?? 0;
                break;

            case PartyAffect.OneAtRandom when Party.Count > 0:
                // RollDice(count, 1) is 1..count, indexed at [roll - 1].
                int roll = Random.Shared.Next(1, Party.Count + 1);
                awarded += Party.Members[roll - 1].GiveExperience(gain.Experience);
                break;

            case PartyAffect.ChanceOnEach:
                foreach (var member in Party.Members)
                {
                    if (Random.Shared.Next(1, 101) <= gain.Chance)
                    {
                        awarded += member.GiveExperience(gain.Experience);
                    }
                }

                break;
        }

        Message = awarded > 0
            ? $"The party gains {awarded} experience."
            : "No one gains experience.";

        return true;
    }

    /// <summary>Puts a treasure's outcome into words for the message line.</summary>
    private string Describe(double coins, int items, int unknown, int experience)
    {
        var parts = new List<string>();

        if (coins > 0)
        {
            parts.Add($"{coins:0} {Money[Money.BaseType].Name.ToLowerInvariant()}");
        }

        if (items > 0)
        {
            parts.Add($"{items} item{(items == 1 ? string.Empty : "s")}");
        }

        string gained = parts.Count > 0
            ? $"You gain {string.Join(" and ", parts)}."
            : "You find nothing of value.";

        if (experience > 0)
        {
            gained += $" ({experience} experience, not yet awarded.)";
        }

        if (unknown > 0)
        {
            // Naming this matters: it means the database lookup failed, which in a port is far
            // likelier to be a reader fault than a design one.
            gained += $" ({unknown} item(s) name no record in this design's database.)";
        }

        return gained;
    }

    /// <summary>
    /// Moves the party to a transfer's destination (<c>TRANSFER_EVENT_DATA</c>).
    /// </summary>
    /// <remarks>
    /// <b>Stairs, teleporters and module transfers are one operation.</b> The only fork is
    /// whether <c>destLevel</c> is the level already loaded, and both sides of it are carried
    /// out — see <see cref="Teleport"/>.
    /// </remarks>
    /// <summary><c>destEP</c> for a destination resolved by a global script.</summary>
    /// <remarks>
    /// <c>HandleTransfer</c> (<c>RunEvent.cpp:975</c>) formats <c>/level+1/x/y</c> into a name and
    /// asks <c>RunGlobalScript("TeleporterDestinations", …)</c> for the real one, so the three
    /// stored fields are <b>arguments, not coordinates</b>.
    /// </remarks>
    public const int ScriptedDestination = -3;

    /// <summary>
    /// Carries out a transfer (<c>GameEvent::HandleTransfer</c>, <c>RunEvent.cpp:959</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>destEP</c> has three meanings and only one of them is "use destX and destY".</b> At
    /// zero or above it is an <i>index into the destination level's entry-point table</i> and the
    /// stored coordinates are ignored entirely (<c>Party.cpp:3495</c>); at
    /// <see cref="ScriptedDestination"/> the fields are script arguments; only otherwise are they
    /// the square to arrive on. This port read them literally in all three cases, which sent a
    /// design using entry points to whatever those fields happened to hold — silently, and to the
    /// wrong square.
    /// </para>
    /// <para>
    /// <b>Stairs, teleporters and module transfers are the same operation.</b>
    /// <c>TRANSFER_EVENT_DATA</c>'s runner never branches on which of the three it is; the
    /// destination decides, and the only fork is whether <c>destLevel</c> is the level already
    /// loaded.
    /// </para>
    /// </remarks>
    private bool Teleport(TransferEvent transfer)
    {
        var destination = transfer.Destination;

        if (destination.DestEntryPoint == ScriptedDestination)
        {
            // The three fields are arguments to a script named after them. A design that does not
            // author one gets nothing -- the reference logs and then transfers to whatever the
            // fields held, which is a square it never named; refusing is the safer half of that.
            if (TeleporterDestinations.Resolve(destination, Scripts, ScriptHost) is not { } resolved)
            {
                Message = "[no TeleporterDestinations script for "
                          + TeleporterDestinations.ScriptName(destination.DestLevel,
                                                              destination.DestX, destination.DestY)
                          + "]";
                return false;
            }

            destination = resolved;
        }

        // The destination is copied out before anything else: it lives in the current level's
        // event, and loading another level frees that. "This data gets wiped when the new level
        // is loaded" is the reference's own comment (Party.cpp:3483) -- and `destination` being a
        // record here means the copy is already made.
        if (destination.DestLevel != LevelIndex)
        {
            if (!LoadLevel(destination.DestLevel))
            {
                Message = $"[teleporter to level {destination.DestLevel}, "
                          + "which could not be read]";
                return false;
            }
        }

        int x = destination.DestX;
        int y = destination.DestY;

        if (destination.DestEntryPoint >= 0)
        {
            // Read from the level just loaded, not the one being left -- "need to use entry point
            // data from loaded level" (Party.cpp:3492).
            if (EntryPoint(destination.DestEntryPoint) is not { } arrival)
            {
                Message = $"[teleporter names entry point {destination.DestEntryPoint}, "
                          + "which this level does not define]";
                return false;
            }

            (x, y) = (arrival.X, arrival.Y);
        }
        else if (destination.DestEntryPoint == StayWhereYouAre)
        {
            (x, y) = (X, Y);
        }

        // A square outside the new level is refused rather than arrived at. The reference sets
        // success = FALSE here too, but only after it has already loaded the new level -- leaving
        // the party on it at the old level's coordinates, which its own comment questions
        // ("reload old level?", Party.cpp:3516).
        if (Map is { } map && (x < 0 || x >= map.Width || y < 0 || y >= map.Height))
        {
            Message = $"[teleporter names ({x}, {y}), which is off level {LevelIndex}]";
            return false;
        }

        X = x;
        Y = y;
        Facing = FacingAfter(destination.Facing);
        Visited.SetVisited(LevelIndex, X, Y);
        Message = $"You are somewhere else: ({X}, {Y}) facing {Facing}.";
        return true;
    }

    /// <summary>
    /// <c>destEP == -2</c>: arrive on the square the party is already standing on.
    /// </summary>
    /// <remarks>
    /// <b>The reference only honours this on a same-level transfer</b> (<c>Party.cpp:3540</c>);
    /// its cross-level branch has no such case, so the stored coordinates are used instead. Since
    /// "stay here" across a level change means a square on a different map, the two readings
    /// differ only for a design that writes something the reference does not really support —
    /// this port honours it either way rather than reproducing the gap.
    /// </remarks>
    public const int StayWhereYouAre = -2;

    /// <summary>
    /// The facing a transfer leaves the party in.
    /// </summary>
    /// <remarks>
    /// <b>Four means "unchanged", and masking it to two bits turns it into north.</b>
    /// <c>if (df == 4) df = facing;</c> (<c>Party.cpp:3520</c>) — a teleporter that means to leave
    /// the party looking the way it came would otherwise spin it, silently and only sometimes.
    /// </remarks>
    private Facing FacingAfter(int stored) =>
        stored == FacingUnchanged ? Facing : (Facing)(stored & 3);

    /// <summary>The sentinel <see cref="FacingAfter"/> reads.</summary>
    public const int FacingUnchanged = 4;

    /// <summary>An entry point on the current level, or null when there is no such slot.</summary>
    /// <remarks>
    /// <b>Called after the destination level is loaded, never before.</b> The reference says so in
    /// as many words — "need to use entry point data from loaded level" (<c>Party.cpp:3492</c>) —
    /// and reading the table of the level being left would place the party by an index that means
    /// something else there.
    /// </remarks>
    private EntryPoint? EntryPoint(int index)
    {
        if (design.Globals.Levels?.Levels.TryGetValue((uint)LevelIndex, out var stats) != true)
        {
            return null;
        }

        return index >= 0 && index < stats!.EntryPoints.Count ? stats.EntryPoints[index] : null;
    }

    /// <summary>The current level's per-cell overrides, or null when the design ships none.</summary>
    private WallOverrides? LevelOverrides(int levelIndex) =>
        design.Globals.Levels?.Levels.TryGetValue((uint)levelIndex, out var stats) == true
            ? stats.Overrides
            : null;

    /// <summary>
    /// Whether the design's global attributes carry <paramref name="key"/> — the test that sets
    /// <c>useWallIndex</c> and <c>useDoorAndOverlayIndex</c> (<c>Level.cpp:3098</c>).
    /// </summary>
    private bool GlobalAslHas(string key) =>
        design.Globals.Attributes.Any(a => string.Equals(a.Key, key, StringComparison.Ordinal));

    /// <summary>
    /// The <c>^</c> expander for event and journal text, bound to the live party, clock and
    /// global ASL.
    /// </summary>
    private string ExpandText(string text) =>
        TextTokens.Expand(text, Party, Days, Hours, Minutes, Globals);

    private ZoneData? zones;

    /// <summary>The level's wall sets, which combat needs to build its map.</summary>
    private IReadOnlyList<WallSetSlot>? wallSets;

    /// <summary>
    /// The art a full-screen event shows where the dungeon view was.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The treasure screen blits the <b>zone's</b> treasure picture, not the event's
    /// (<c>RunEvent.cpp:6588</c>): <c>currPic = levelData.zoneData.zones[zone].treasurePicture</c>,
    /// with the zone taken from the party's own cell. So two treasures on one level can look
    /// different, and the event carries nothing that says which.
    /// </para>
    /// <para>
    /// Null when the design ships no art for it, which is the ordinary case rather than an error —
    /// the area simply stays empty, as it does when <c>currPic.key</c> is 0.
    /// </para>
    /// </remarks>
    /// <summary>
    /// The combat terrain sheet for the zone the party is standing in.
    /// </summary>
    /// <remarks>
    /// <b>Combat art belongs to the zone, not the design</b> (<c>Dgngame.cpp:1126</c>) — each zone
    /// names an indoor and an outdoor sheet, and which one is used depends on the encounter rather
    /// than on the zone. The indoor one is taken here because outdoor encounters need
    /// <c>GenerateOutdoorCombatMap</c>, which is unported.
    /// </remarks>
    private Surface? CombatArt()
    {
        if (zones is null || Map is null)
        {
            return null;
        }

        int zone = Map.At(X, Y)?.Zone ?? 0;
        if (zone < 0 || zone >= zones.Zones.Count)
        {
            return null;
        }

        string name = zones.Zones[zone].IndoorCombatArt;
        return string.IsNullOrEmpty(name) ? null : design.Art(name);
    }

    /// <summary>
    /// The combat cursor's art, named by <c>DEF_COMBAT_CURSOR</c> in the design's config.
    /// </summary>
    /// <remarks>
    /// The reference keeps a hard-coded default (<c>cu_DefCC.png</c>, <c>PicSlot.cpp:104</c>) that
    /// config overrides; every reference design sets the token, so the fallback is unused here.
    /// </remarks>
    private Surface? CursorArt()
    {
        design.Config.Rewind();
        return design.Config.TryGetValue("DEF_COMBAT_CURSOR", out string name)
               && !string.IsNullOrEmpty(name)
            ? design.Art(name)
            : null;
    }

    private Surface? ScreenArt()
    {
        // CoversRoster means a sheet is over the whole screen, and the zone's picture belongs to
        // the screen underneath it. UpdateViewCharacterScreen blits a picture of its own -- the
        // character's portrait -- which this port does not model, so it draws nothing rather than
        // leaving the treasure showing through the stats.
        if (!Runner.OwnsScreen || Runner.CoversRoster || zones is null || Map is null)
        {
            return null;
        }

        int zone = Map.At(X, Y)?.Zone ?? 0;
        if (zone < 0 || zone >= zones.Zones.Count)
        {
            return null;
        }

        string file = zones.Zones[zone].TreasurePicture.FileName;
        return file.Length > 0 ? design.Art(file) : null;
    }

    /// <summary>Feeds input to the event on screen.</summary>
    /// <summary>
    /// One turn of the engine's clock, run whether or not the player pressed anything
    /// (<c>GameEvent::OnCycle</c>).
    /// </summary>
    /// <returns>Whether anything changed and the screen should be redrawn.</returns>
    /// <remarks>
    /// <b>Only the rest screen uses this so far.</b> Time-dependent effects are handled where the
    /// clock advances: <c>PartyTime.Advance</c> runs through <c>Runner.ProcessTime</c> and covers
    /// spell expiry, the rest tally and the auto-heal. This method only advances the runner's rest
    /// clock.
    /// </remarks>
    public bool Cycle()
    {
        if (Combat is not null || !Runner.IsActive)
        {
            return false;
        }

        var step = Runner.Cycle();

        if (step.Kind == EventStepKind.Running)
        {
            return Runner.RestOpen;
        }

        Apply(step);
        return true;
    }

    private bool UpdateEvent(InputEvent input)
    {
        var currentEvent = Runner.Current;
        var step = Runner.Handle(input);

        if (Runner.StartAdventureRequested)
        {
            Runner.Cancel();
            StartAdventure();
            return true;
        }

        if (step.Kind == EventStepKind.Running)
        {
            // A menu entry this port has not built reports itself rather than doing nothing.
            Message = Runner.Unimplemented ?? Message;
            return true;
        }

        // TAKE has to be read before Apply resets the runner. The runner owns no party, so
        // handing the treasure over is the host's job -- which is also why the silent form is
        // consumed in ExecuteWithoutInput and never reaches the runner at all.
        if (Runner.TakeRequested && currentEvent is TreasureEvent treasure)
        {
            GiveTreasure(treasure);
        }

        Apply(step);
        return true;
    }

    private void StartAdventure()
    {
        Message = string.Empty;
        EnsureAdventureMenu();
        AdventureMenu.SetCurrentItem(AdventureArea);
    }

    /// <summary>Acts on a finished event's outcome.</summary>
    /// <remarks>
    /// <b>A fight's treasure screen borrows the combat event's chain, not its own.</b> The
    /// synthesised event carries the combat event's base, so its chain fields point wherever the
    /// combat event pointed — following them here would run the same destination twice. The
    /// destination held back when the screen was raised wins instead.
    /// </remarks>
    private void Apply(EventStep step)
    {
        CurrentEvent = null;
        Runner.Cancel();

        if (pendingChain is { } afterCombat)
        {
            pendingChain = null;
            FollowChain(afterCombat);
            return;
        }

        if (step.Kind == EventStepKind.Chain)
        {
            FollowChain(step.ChainTo);
        }
    }

    /// <summary>
    /// Starts the chained event, if there is one and it exists.
    /// </summary>
    /// <remarks>
    /// A chain naming an event the level does not contain is not an error — the original pushes a
    /// do-nothing event and carries on. Reported, though, because in a port it is far more likely
    /// to mean the reader dropped an event than that the design is wrong.
    /// </remarks>
    /// <summary>
    /// How many events one step onto a cell may run before the chain is assumed to be a loop.
    /// </summary>
    /// <remarks>
    /// <b>Not a rule from the reference</b>, which has no limit: it pushes and pops an event stack
    /// and a design that chains an event to itself simply hangs. Chains of chains are ordinary —
    /// <c>Case.dsn</c> alone holds 165 <c>CHAIN_EVENT</c>s — so a cycle is a mistake a design can
    /// easily make, and a hang gives the author nothing to go on. The cap is far above any real
    /// chain and reports where it stopped.
    /// </remarks>
    public const int MaxChainDepth = 256;

    private int chainDepth;

    private void FollowChain(uint? id)
    {
        if (id is not uint target || events is null)
        {
            return;
        }

        var next = events.ById(target);
        if (next is null)
        {
            Message = $"[chain to event {target}, which this level does not contain]";
            return;
        }

        if (chainDepth >= MaxChainDepth)
        {
            Message = $"[event chain exceeded {MaxChainDepth} steps at event {target} -- " +
                      "the design most likely chains an event back to itself]";
            return;
        }

        chainDepth++;
        try
        {
            StartEvent(next);
        }
        finally
        {
            chainDepth--;
        }
    }

    /// <summary>Draws the current state and returns the framebuffer.</summary>
    public Surface Render()
    {
        screen.ClipRect = screen.Bounds;
        screen.Fill(0xFF000000);

        var config = design.Config;
        config.Rewind();

        var horizontal = design.Art(config.TryGetValue("DEF_HORZ_BAR", out string horz, consume: false)
            ? horz
            : "border_Horizontal.png");
        var vertical = design.Art(config.TryGetValue("DEF_VERT_BAR", out string vert, consume: false)
            ? vert
            : "border_Vertical.png");

        if (horizontal is not null)
        {
            Blit(config, horizontal, "HORZ_BAR_LONG", "HORZ_BAR_TOP");
            Blit(config, horizontal, "HORZ_BAR_LONG_2", "HORZ_BAR_MIDDLE");
            Blit(config, horizontal, "HORZ_BAR_LONG_3", "HORZ_BAR_BOTTOM");
        }

        if (vertical is not null)
        {
            Blit(config, vertical, "VERT_BAR_LONG", "VERT_BAR_LEFT");
            Blit(config, vertical, "VERT_BAR_SHORT", "VERT_BAR_MIDDLE");
            Blit(config, vertical, "VERT_BAR_LONG", "VERT_BAR_RIGHT");
        }

        var frame = design.Art(config.TryGetValue("DEF_FRAME", out string defaultFrame,
                                                  consume: false)
            ? defaultFrame
            : "border_Viewport.png");
        if (frame is not null && config.TryGetPoint("VIEWPORT_FRAME", out int fx, out int fy))
        {
            Blitter.BlitOpaque(screen, fx, fy, frame);
        }

        // A full-screen event replaces the dungeon view rather than drawing over it. The treasure
        // screen is UpdateSmallSprite (Screen.cpp:340): ClearAdventureBackground, then the zone's
        // treasure picture where the viewport was, then the roster, menu and text -- updateViewport
        // is never called. Drawing the corridor underneath is what put the item list on top of a
        // wall.
        var backdrop = design.Art("backdrop_IndoorGreyStone.png", SurfaceKind.Background);
        if (config.TryGetRect("VIEWPORT_RECT", out int vx, out int vy, out int vr, out int vb))
        {
            if (Combat is not null)
            {
                // Combat owns the whole viewport, the same way a full-screen event does. The
                // terrain sheet comes off the zone the party is standing in, not the design.
                Combat.Render(screen, CombatArt(), new SurfaceRect(vx, vy, vr, vb),
                              cursorArt: CursorArt());
            }
            else if (Runner.OwnsScreen)
            {
                // The zone's picture takes the viewport's place, drawn through the colour key
                // like every other sprite -- blitView asks for SmallPicDib | SpriteDib.
                if (ScreenArt() is { } art)
                {
                    Blitter.BlitTransparent(screen, vx, vy, art);
                }
            }
            else
            {
                if (backdrop is not null)
                {
                    Blitter.BlitOpaque(screen, vx, vy, backdrop);
                }

                DrawWalls(vx, vy, new SurfaceRect(vx, vy, vr, vb));
            }
        }

        DrawText(config);
        return screen;
    }

    /// <summary>
    /// Draws the corridor's walls into the viewport.
    /// </summary>
    /// <remarks>
    /// Square 0 plus squares 5-14; only 1, 2, 3 and 4 remain. The clip is the viewport
    /// rectangle, because a wall slot's own offsets can place it outside and the original relies on
    /// the viewport being a separate, smaller surface to cut that off.
    /// </remarks>
    private void DrawWalls(int viewportX, int viewportY, SurfaceRect viewport)
    {
        if (resolver is null || wallFormats.Count == 0 || Map is null)
        {
            return;
        }

        var view = Map.View(X, Y, Facing);
        var saved = screen.ClipRect;

        try
        {
            screen.ClipRect = viewport;

            // Far squares first. The original draws back to front and relies on the keyed blits to
            // let nearer walls cover further ones, so the order is load-bearing rather than
            // cosmetic.
            // The two far corner squares, whose slivers sit behind everything else.
            foreach (int square in new[] { 0, 1 })
            {
                string? file = resolver.ArtFor(view, square, Facing, WallLayer.Wall);
                var sheet = file is null ? null : design.Art(file, SurfaceKind.Wall);
                RendererFor(sheet)?.RenderFarSquare(screen, view, resolver, Facing, square,
                                                    viewportX, viewportY,
                                                    f => design.Art(f, SurfaceKind.Wall));
            }

            // Square 2 sits between the far corners and the near squares.
            {
                string? file = resolver.ArtFor(view, 2, Facing, WallLayer.Wall);
                var sheet = file is null ? null : design.Art(file, SurfaceKind.Wall);
                RendererFor(sheet)?.RenderSquare2(screen, view, resolver, Facing,
                                                  viewportX, viewportY,
                                                  f => design.Art(f, SurfaceKind.Wall));
            }

            // Far to near, so a nearer wall's keyed blit covers a further one.
            //
            // The renderer is chosen from *any* face that resolves, not from the front one. An
            // earlier revision picked the sheet from the front face and skipped the whole square
            // when it was empty -- which silently discarded square 9, whose front face is often
            // clear while its left and right walls are the corridor sides the player actually
            // sees. Every pass then re-resolves its own sheet inside RenderSquare, so a square
            // mixing two wall packs still cuts each from its own format.
            foreach (int square in ViewportRenderer.SquarePasses.Keys.OrderBy(s => s))
            {
                var sheet = FirstSheet(view, square);
                RendererFor(sheet)?.RenderSquare(screen, view, resolver, Facing, square,
                                                 viewportX, viewportY,
                                                 f => design.Art(f, SurfaceKind.Wall));
            }
        }
        finally
        {
            screen.ClipRect = saved;
        }
    }

    /// <summary>
    /// The first wall sheet any of a square's passes resolves to, or null when none do.
    /// </summary>
    /// <remarks>
    /// Used only to choose the format. A square draws nothing when every face is clear, but one
    /// clear face must not suppress the others.
    /// </remarks>
    private Surface? FirstSheet(ViewMap view, int square)
    {
        if (resolver is null || !ViewportRenderer.SquarePasses.TryGetValue(square, out var passes))
        {
            return null;
        }

        foreach (var pass in passes)
        {
            var face = pass.Direction switch
            {
                ViewportRenderer.PassDirection.Left => (Facing)(((int)Facing + 3) & 3),
                ViewportRenderer.PassDirection.Right => (Facing)(((int)Facing + 1) & 3),
                _ => Facing,
            };

            string? file = resolver.ArtFor(view, square, face, WallLayer.Wall);
            if (file is not null && design.Art(file, SurfaceKind.Wall) is Surface sheet)
            {
                return sheet;
            }
        }

        return null;
    }

    /// <summary>The renderer whose format matches a sheet's dimensions, or the default.</summary>
    private ViewportRenderer? RendererFor(Surface? sheet)
    {
        if (sheet is null)
        {
            return null;
        }

        var format = WallFormatReader.SelectFor(wallFormats, sheet.Width, sheet.Height);
        return format is null ? null : new ViewportRenderer(format);
    }

    private void Blit(DesignConfig config, Surface art, string sourceKey, string destinationKey)
    {
        if (!config.TryGetRect(sourceKey, out int l, out int t, out int r, out int b) ||
            !config.TryGetPoint(destinationKey, out int x, out int y))
        {
            return;
        }

        // The *_LONG keys are source rectangles into a sheet of stacked strips, not destinations.
        if (new SurfaceRect(l, t, r, b).TryClipTo(art.Bounds, out var source))
        {
            Blitter.BlitOpaque(screen, x, y, art, source);
        }
    }

    private void DrawText(DesignConfig config)
    {
        var font = design.Font(design.RequestedFontHeight);
        if (font is null)
        {
            return;
        }

        // The treasure screen keeps the roster (UpdateSmallSprite calls displayPartyNames); the
        // character sheet does not (UpdateViewCharacterScreen does not). So screen ownership is not
        // one flag but a question per element, and this is the element the two screens disagree on.
        if (!Runner.CoversRoster && config.TryGetInts("PARTYNAMES", out int[] roster, 4))
        {
            DrawRoster(font, roster[2], roster[3]);
        }

        DrawMessageBox(config, font);

        if (Combat is not null)
        {
            MenuRenderer.Draw(screen, Combat.Menu, font);
        }
        else if (!Runner.IsActive)
        {
            MenuRenderer.Draw(screen, AdventureMenu, font);
        }
    }

    /// <summary>
    /// Draws the party roster and the clock in the config's <c>PARTYNAMES</c> column.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Transcribed from <c>displayPartyNames</c> (<c>UAFWin/Disptext.cpp:1022</c>): a
    /// <c>NAME</c>/<c>AC</c>/<c>HP</c> header, then one row per member. <b>The line height is the
    /// font's tallest glyph plus two</b>, and <b>the step comes before each row rather than after
    /// it</b>, so the first name sits one full line below the header rather than against it.
    /// </para>
    /// <para>
    /// Colour carries the status: a name is blue when the character is ready to train and green
    /// otherwise; hit points are red at zero or below, yellow when below the maximum, green at
    /// full. That is the whole of the status display — there is no separate condition column.
    /// </para>
    /// <para>
    /// The design name and the position/clock lines below are the port's own diagnostics rather
    /// than anything the original draws. They earn their place while the engine is being built out.
    /// </para>
    /// </remarks>
    private void DrawRoster(BitmapFont font, int x, int y)
    {
        int lineHeight = font.Atlas.MaxCharHeight + 2;

        font.Draw(screen, x, y, design.Name, tint: 0xFFE8C86A);
        y += lineHeight;

        font.Draw(screen, x, y, "NAME", tint: FontPalette.Resolve(FontColor.White));
        font.Draw(screen, x + ArmorClassColumn, y, " AC",
                  tint: FontPalette.Resolve(FontColor.White));
        font.Draw(screen, x + HitPointColumn, y, " HP",
                  tint: FontPalette.Resolve(FontColor.White));

        for (int i = 0; i < Party.Count; i++)
        {
            var member = Party.Members[i];

            // The step comes first, matching the original's `y += LineHeight` at the head of the
            // loop body -- so the header and the first row are never on the same line.
            y += lineHeight;

            uint nameTint = FontPalette.Resolve(
                member.ReadyToTrain ? FontColor.Blue : FontColor.Green);

            var hitPoints = member.HitPoints <= 0 ? FontColor.Red
                          : member.HitPoints < member.MaxHitPoints ? FontColor.Yellow
                          : FontColor.Green;

            // The active character is drawn highlighted, which is the same reverse video the menu
            // uses -- here it marks whose turn it is rather than what a keypress would choose.
            if (i == Party.ActiveCharacter)
            {
                screen.FillRect(
                    new SurfaceRect(x, y, x + font.GetTextWidth(member.Name), y + lineHeight - 2),
                    MenuPalette.Default.HighlightBackground);
                font.Draw(screen, x, y, member.Name, tint: MenuPalette.Default.HighlightInk);
            }
            else
            {
                font.Draw(screen, x, y, member.Name, tint: nameTint);
            }

            font.Draw(screen, x + ArmorClassColumn, y, $"{member.ArmorClass}", tint: nameTint);
            font.Draw(screen, x + HitPointColumn, y, $"{member.HitPoints}",
                      tint: FontPalette.Resolve(hitPoints));
        }

        y += lineHeight + 2;
        font.Draw(screen, x, y, $"({X}, {Y}) facing {Facing}", tint: 0xFFF0E6D2);
        y += lineHeight;

        font.Draw(screen, x, y, $"Day {Days}  {Hours:00}:{Minutes % 60:00}", tint: 0xFF9A9AB0);
        y += lineHeight;

        font.Draw(screen, x, y, $"{Steps} steps", tint: 0xFF9A9AB0);
    }

    /// <summary>
    /// Wraps <see cref="Message"/> into the design's text box and draws the current page.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The box comes from the design's own config — <c>TEXTBOX</c> or <c>TEXTBOX_RECT</c>, plus
    /// <c>TextBox_Lines</c> — and is then narrowed against the loaded font, exactly as
    /// <c>GetTextBoxCharWidth</c> does. Wrapping at the raw config width instead overruns by half a
    /// character, which shows only on the occasional line and is the sort of thing that gets
    /// blamed on the font.
    /// </para>
    /// <para>
    /// Re-wrapping is skipped when neither the text nor the width has changed, so a stationary
    /// party does not re-run the scanner every frame.
    /// </para>
    /// </remarks>
    private void DrawMessageBox(DesignConfig config, BitmapFont font)
    {
        EnsurePresentation(font);
        var box = TextBox!;

        // An event on screen owns the text box and the menu -- the message line is what the engine
        // says when nothing else is speaking.
        if (Runner.IsActive)
        {
            Runner.Render(screen);

            // An event this port only names has no text of its own, so the line still says so.
            if (Runner.Unimplemented is null)
            {
                return;
            }
        }

        if (Message.Length == 0)
        {
            return;
        }

        if (!string.Equals(wrappedMessage, Message, StringComparison.Ordinal)
            || wrappedWidth != box.Width)
        {
            TextFormatter.Format(Message, box.Width, font, MessageBox);
            MessageBox.FirstBox();
            wrappedMessage = Message;
            wrappedWidth = box.Width;
        }

        MessageBox.LinesPerBox = box.Lines;
        FormattedTextRenderer.DrawBox(screen, font, MessageBox, box.X, box.Y);
    }

    /// <summary>
    /// Reads the text box out of the design's config, falling back to the engine's own defaults.
    /// </summary>
    /// <remarks>
    /// <c>Screen_Width</c> only matters to the <c>TEXTBOX</c> form, which takes its width as the
    /// screen less the left inset doubled — so a design that sets one and not the other still gets
    /// a box the right shape.
    /// </remarks>
    private TextBoxMetrics ResolveTextBox(DesignConfig config, BitmapFont font)
    {
        (int, int)? textbox = config.TryGetPoint("TEXTBOX", out int tx, out int ty, consume: false)
            ? (tx, ty)
            : null;

        (int, int, int, int)? rect =
            config.TryGetRect("TEXTBOX_RECT", out int l, out int t, out int r, out int b,
                              consume: false)
                ? (l, t, r, b)
                : null;

        int screenWidth = int.TryParse(config.GetString("Screen_Width", consume: false),
                                       out int width) && width > 0
            ? width
            : screen.Width;

        int? lines = config.TryGetValue("TextBox_Lines", out string lineText, consume: false)
                     && int.TryParse(lineText, out int lineCount) && lineCount > 0
            ? lineCount
            : null;

        return TextBoxMetrics.FromConfig(screenWidth, textbox, lines, rect).ForFont(font);
    }
}
