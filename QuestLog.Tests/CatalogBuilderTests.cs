using QuestLog.Data;
namespace QuestLog.Tests;

public class CatalogBuilderTests
{
    static QRecord Unique(string id, string name) { var r = new QRecord(id, "CHARACTER", name, "test.mod"); r.Bools["unique"] = true; return r; }
    static QRecord Action(string id, int code) { var r = new QRecord(id, "DIALOG_ACTION", ""); r.Ints["action name"] = code; return r; }
    static QRecord Cond(string id, int code) { var r = new QRecord(id, "DIALOG_ACTION", ""); r.Ints["condition name"] = code; return r; }

    static QData World()
    {
        var d = new QData();
        d.Add(Action("pay", 9)); d.Add(Action("bounty", 10)); d.Add(Cond("carrybounty", 4));
        d.Add(new QRecord("hn", "FACTION", "The Holy Nation")); d.Add(new QRecord("shek", "FACTION", "Shek Kingdom"));
        d.Add(Unique("moll", "Moll").With("faction", "fn").With("dialogue", "molltalk"));
        var seta = Unique("seta", "Seta").With("bounty factions", "shek"); seta.Ints["bounty amount"] = 40000; d.Add(seta);
        d.Add(new QRecord("guardian", "CHARACTER", "Hundred Guardian").With("faction", "shek").With("dialogue", "turnin"));
        d.Add(new QRecord("molltalk", "DIALOGUE", "Moll").With("lines", "m1"));
        d.Add(new QRecord("m1", "DIALOGUE_LINE", "").With("target carrying character", "seta").With("effects", "pay", 500)
            .With("world state", "ws-seta", 1));
        var ws = new QRecord("ws-seta", "WORLD_EVENT_STATE", "Seta dead").With("NPC is", "seta", 0); d.Add(ws);
        d.Add(new QRecord("turnin", "DIALOGUE", "Claim").With("lines", "t1"));
        d.Add(new QRecord("t1", "DIALOGUE_LINE", "").With("conditions", "carrybounty").With("effects", "bounty"));
        d.Add(new QRecord("sq-g", "SQUAD_TEMPLATE", "Guardians").With("leader", "guardian"));
        d.Add(new QRecord("sq-s", "SQUAD_TEMPLATE", "Seta squad").With("leader", "seta"));
        d.Add(new QRecord("admag", "TOWN", "Admag").With("residents", "sq-g"));
        d.Add(new QRecord("stack", "TOWN", "Stack").With("residents", "sq-s"));
        d.Add(new QRecord("map1", "MAP_ITEM", "Old Map").With("towns", "stack"));
        return d;
    }

    [Fact]
    public void AnAddedModQuestKeepsItsTaskAndCanCompleteFromItsOwnReward()
    {
        var data = new QData();
        var giver = new QRecord("porter", "CHARACTER", "Capitana Nerea", "Synthetic Expedition.mod");
        giver.Bools["unique"] = true;
        data.Add(giver.With("dialogue", "expedition"));
        data.Add(new QRecord("sample", "ITEM", "Muestra", "Synthetic Expedition.mod"));
        data.Add(new QRecord("receipt", "ITEM", "Recibo", "Synthetic Expedition.mod"));
        data.Add(new QRecord("expedition", "DIALOGUE", "Expedición", "Synthetic Expedition.mod").With("lines", "handoff"));
        data.Add(new QRecord("handoff", "DIALOGUE_LINE", "Entrega", "Synthetic Expedition.mod")
            .With("target has item", "sample").With("give item", "receipt", 1));

        var catalog = CatalogBuilder.Build(data);
        var quest = catalog.Listed.Single(e => e.Subject == "porter");
        Assert.Equal("Synthetic Expedition.mod", quest.Source);
        Assert.Equal(["expedition"], Assert.Single(quest.Tasks).Dialogues);
        Assert.True(QuestLog.Ui.HeardLines.StartsLead(quest, "expedition"));
        Assert.False(QuestLog.Ui.HeardLines.StartsLead(quest, "ambient"));
        var progress = QuestLog.Live.Steps.Of(quest, catalog, null, new HashSet<string> { "expedition" });
        Assert.Equal(QuestLog.Live.QuestStatus.Done, QuestLog.Live.Status.Of(quest, new FakeWorld(), progress).Status);
    }

    [Fact]
    public void BuildsEveryGroup()
    {
        var cat = CatalogBuilder.Build(World());
        var moll = cat.ById["Storylines:moll"];
        Assert.Equal(["seta"], moll.Targets);
        Assert.Equal(["ws-seta"], moll.CompletingStates);
        Assert.Contains("Seta", moll.Wants);
        var bounty = cat.ById["Bounties:seta"];
        Assert.Equal(40000, bounty.Bounty);
        Assert.Equal(["stack"], bounty.HomeTowns);
        Assert.Equal("Shek Kingdom", bounty.PostedBy);                                   // its own row, not "Wants: Wanted by ..."
        Assert.Equal(CatalogBuilder.BountyWants, bounty.Wants);
        Assert.Equal("c.40,000 bounty (c.20,000 for the body)", bounty.Gives);
        Assert.Equal([CatalogBuilder.TurnInPointId("admag")], bounty.TurnIns);          // the town's turn-in point
        Assert.Equal(["stack"], cat.ById["Exploration:map1"].Revealed);
        Assert.Equal(1, cat.PersonalUniques);
        Assert.Equal(1, cat.BountyUniques);
        Assert.True(cat.IsQuestCharacter("seta"));
    }

    [Fact]
    public void TurnInPeopleAreListedOncePerTownAsItsTurnInPoint()
    {
        var d = World();
        d.Add(new QRecord("samurai", "CHARACTER", "Samurai Guard").With("faction", "shek").With("dialogue", "turnin"));
        d.Add(new QRecord("sq-sam", "SQUAD_TEMPLATE", "Samurai").With("leader", "samurai"));
        d.Find("admag")!.With("residents", "sq-sam");
        var cat = CatalogBuilder.Build(d);
        var point = cat.ById[CatalogBuilder.TurnInPointId("admag")];
        Assert.True(point.Listed);
        Assert.Equal("Admag", point.Title);                                             // titled by its town: the people read alike everywhere
        Assert.Equal("Hundred Guardian, Samurai Guard", point.PeopleNames);
        Assert.Equal("Admag", point.Where);
        Assert.Equal(["shek"], point.FactionIds);
        Assert.Equal(["guardian", "samurai"], point.People);
        Assert.True(point.BountyDesk);
        Assert.Contains("Pays bounties posted by Shek Kingdom", point.Gives);
        var person = cat.ById["TurnIns:guardian:admag"];
        Assert.False(person.Listed);                                                    // reached through its point
        Assert.Equal(1, cat.Count(QuestGroup.TurnIns));
        Assert.Contains(person, cat.BySubject["guardian"]);
        Assert.DoesNotContain("", cat.BySubject.Keys);                                   // a point has no subject
    }

    [Fact]
    public void EachDialogueIsItsOwnTask()
    {
        var d = World();
        d.Add(new QRecord("claw", "ITEM", "Beak Thing Claw")); d.Add(new QRecord("note", "ITEM", "Note From Moll"));
        d.Find("moll")!.With("dialogue", "molltask2");
        d.Add(new QRecord("molltask2", "DIALOGUE", "Moll's other job").With("lines", "m2"));
        d.Add(new QRecord("m2", "DIALOGUE_LINE", "").With("target has item", "claw").With("give item", "note", 1));
        var moll = CatalogBuilder.Build(d).ById["Storylines:moll"];
        Assert.Equal(2, moll.Tasks.Count);
        Assert.DoesNotContain(moll.Tasks, t => t.Wants.Contains(" or Beak Thing Claw"));  // two jobs, not one merged "or"
        Assert.Contains(moll.Tasks, t => t.Wants == "Have Beak Thing Claw" && t.Gives == "Note From Moll");
        Assert.EndsWith(". And 1 more task", moll.Wants);
    }

    [Fact]
    public void NamesAreCleanedForThePlayer()
    {
        Assert.Equal("Hundred Guardian", RecordNames.Clean("Hundred Guardian /SKNAME/"));
        Assert.Equal("Bastard King", RecordNames.Clean("Bastard King, /SKNAME/"));        // no dangling comma
        Assert.Equal("Bastard King", RecordNames.Clean("Bastard King,"));
        Assert.Equal("/HNNAME/", RecordNames.Clean("/HNNAME/"));                           // only tokens: kept as it is (the title falls back)
        Assert.True(RecordNames.IsTokenOnly(" /GENNAME/ "));
        Assert.True(RecordNames.LooksInternal("_Bounty Test Char"));
        Assert.True(RecordNames.LooksInternal("startoff- Wanderer squad -test Vikings"));
        Assert.False(RecordNames.LooksInternal("Contest Winner"));                         // whole words only
        Assert.False(RecordNames.LooksInternal("Testament Keeper"));
        Assert.Equal("Four-Teeth' Milton", RecordNames.SortKey("'Four-Teeth' Milton"));
        Assert.Equal("Seta", RecordNames.Listing(["Seta", "Seta"], 3));
        Assert.Equal("a, b (+2 more)", RecordNames.Listing(["a", "b", "c", "d"], 2));
    }

    [Fact]
    public void ANameMadeOnlyOfTokensUsesItsSquadIfThatReadsLikeAName()
    {
        var d = World();
        d.Add(new QRecord("inq", "CHARACTER", "/HNNAME/").With("faction", "hn").With("dialogue", "turnin"));
        d.Add(new QRecord("sq-i", "SQUAD_TEMPLATE", "Inquisitor Patrol").With("leader", "inq"));
        d.Add(new QRecord("anon", "CHARACTER", " /GENNAME/ ").With("faction", "hn").With("dialogue", "turnin"));
        d.Add(new QRecord("sq-x", "SQUAD_TEMPLATE", "startoff- Wanderer squad -test Vikings").With("leader", "anon"));
        d.Add(new QRecord("vag", "CHARACTER", "/GENNAME/").With("dialogue", "turnin"));
        d.Add(new QRecord("sq-v", "SQUAD_TEMPLATE", "peasant vagrants (civil war)").With("leader", "vag"));
        d.Find("admag")!.With("residents", "sq-i").With("residents", "sq-x").With("residents", "sq-v");
        var cat = CatalogBuilder.Build(d);
        Assert.Equal("Inquisitor Patrol", cat.ById["TurnIns:inq:admag"].Title);
        Assert.Equal("Holy Nation member", cat.ById["TurnIns:anon:admag"].Title);        // an editor's test squad name is skipped
        Assert.Equal("Peasant vagrants (civil war)", cat.ById["TurnIns:vag:admag"].Title);
        Assert.Equal("Holy Nation member",
            CatalogBuilder.DisplayName(new QRecord("z", "CHARACTER", "/HNNAME/").With("faction", "hn"), d, Ownership.Build(d)));
    }

    [Fact]
    public void FlagsANameThatOnlyTheSpawnMakes()
    {
        var d = World();
        var r = new QRecord("lone", "CHARACTER", "/UCNAME/", "Dialogue.mod").With("dialogue", "molltalk"); r.Bools["unique"] = true; d.Add(r);
        var cat = CatalogBuilder.Build(d);
        Assert.True(cat.ById["Storylines:lone"].NameAtSpawn);
        // no squad, no faction: a stand-in until the spawn's name is seen
        Assert.Equal("Unnamed quest giver", cat.ById["Storylines:lone"].Title);
        Assert.False(cat.ById["Storylines:moll"].NameAtSpawn);
    }

    [Fact]
    public void AVariantNoPlacedTownListsIsNamedAsItsTown()
    {
        var d = World();
        d.Add(new QRecord("hamlet-v", "TOWN", "Hamlet (override) half rebuilt valtena").With("residents", "sq-g"));
        var cat = CatalogBuilder.Build(d);
        Assert.Equal("Hamlet", cat.ById[CatalogBuilder.TurnInPointId("hamlet-v")].Where);
    }

    [Fact]
    public void WantsNamesHaveNoSpawnTokens()
    {
        var d = World();
        d.Add(new QRecord("market", "CHARACTER", "Market Master /UCNAME/"));
        d.Find("m1")!.With("target carrying character", "market");
        var moll = CatalogBuilder.Build(d).ById["Storylines:moll"];
        Assert.DoesNotContain("/UCNAME/", moll.Wants);
        Assert.Contains("Market Master", moll.Wants);
    }

    [Fact]
    public void EditorAndTestRecordsAreFlagged()
    {
        var d = World();
        var test = Unique("t", "_Bounty Test Char").With("bounty factions", "shek"); test.Ints["bounty amount"] = 10000; d.Add(test);
        var cat = CatalogBuilder.Build(d);
        Assert.True(cat.ById["Bounties:t"].Internal);
        Assert.False(cat.ById["Bounties:seta"].Internal);
    }

    [Fact]
    public void KeepsWhatTheStepsRulesNeed()
    {
        var d = World();
        d.Add(new QRecord("mollnext", "DIALOGUE", "Moll again").With("lines", "m2"));
        d.Find("mollnext")!.Bools["locked"] = true;
        d.Find("m1")!.With("unlocks", "mollnext");
        d.Add(Action("take", 8)); d.Add(Action("join", 18)); d.Add(Action("sell", 50)); d.Add(Action("bail", 43));
        d.Add(new QRecord("m2", "DIALOGUE_LINE", "").With("target has item", "claw").With("give item", "note"));
        d.Find("moll")!.With("dialogue", "mollnext");
        d.Add(Unique("ruka", "Ruka").With("dialogue", "rukatalk"));
        d.Add(new QRecord("rukatalk", "DIALOGUE", "Hire").With("lines", "r1"));
        d.Add(new QRecord("r1", "DIALOGUE_LINE", "").With("effects", "take", 6000).With("effects", "join"));
        d.Add(new QRecord("slaver", "CHARACTER", "Slaver").With("faction", "hn").With("dialogue", "slaves"));
        d.Add(new QRecord("slaves", "DIALOGUE", "Sell").With("lines", "s1"));
        d.Add(new QRecord("s1", "DIALOGUE_LINE", "").With("effects", "sell"));
        d.Add(new QRecord("sq-sl", "SQUAD_TEMPLATE", "Slavers").With("leader", "slaver"));
        d.Find("stack")!.With("residents", "sq-sl");
        var cat = CatalogBuilder.Build(d);

        var talk = cat.Dialogues["molltalk"];
        Assert.False(talk.StartsLocked);
        Assert.Equal(["m1"], talk.RewardLines);                                         // it pays c.500
        Assert.True(cat.Dialogues["mollnext"].StartsLocked);
        Assert.Equal(["m2"], cat.Dialogues["mollnext"].RewardLines);                    // it gives an item
        Assert.False(cat.Dialogues["mollnext"].ClosedByOthers);
        Assert.True(talk.ClosesAfterReward);                                            // m1 pays and unlocks the next: closed only after it
        var moll = cat.ById["Storylines:moll"];
        Assert.Equal(["mollnext", "molltalk"], moll.Tasks.SelectMany(t => t.Dialogues).Order());
        Assert.Equal(moll.Tasks.SelectMany(t => t.Dialogues), cat.GiverDialogues["moll"]);
        Assert.Equal(6000, cat.ById["Recruits:ruka"].Cost);                             // a hire's price
        var point = cat.ById[CatalogBuilder.TurnInPointId("stack")];
        Assert.True(point.BuysPrisoners);
        Assert.False(point.BountyDesk);
        Assert.Equal("Bring someone to sell as a slave", point.Wants);
        Assert.Equal("Seta", cat.TargetNames["seta"]);
    }

    [Fact]
    public void ADialogueAnotherOneLocksIsMarked()
    {
        var d = World();
        d.Add(new QRecord("mollnext", "DIALOGUE", "Moll again").With("lines", "m2"));
        d.Add(new QRecord("m2", "DIALOGUE_LINE", "").With("target has item", "claw").With("give item", "note").With("locks", "mollnext"));
        d.Find("m1")!.With("locks", "mollnext");                                       // the first talk closes the second branch
        d.Find("moll")!.With("dialogue", "mollnext");
        var cat = CatalogBuilder.Build(d);
        Assert.True(cat.Dialogues["mollnext"].ClosedByOthers);
        Assert.False(cat.Dialogues["molltalk"].ClosedByOthers);                        // its own "locks" of itself would not count
    }

    [Fact]
    public void ALineThatOnlySoursRelationsIsNoReward()
    {
        Assert.False(CatalogBuilder.IsRewardLine(new([], [new(RewKind.Relations, "hn", -20)], [], "")));
        Assert.True(CatalogBuilder.IsRewardLine(new([], [new(RewKind.Relations, "hn", 20)], [], "")));
        Assert.True(CatalogBuilder.IsRewardLine(new([], [new(RewKind.Give, "note")], [], "")));
        Assert.False(CatalogBuilder.IsRewardLine(new([], [new(RewKind.Action, "TAKE_MONEY", 100)], [], "")));
    }

    [Fact]
    public void BailIsNotBuyingPrisoners()          // police chiefs offer bail beside bounty pay: they do not take prisoners off you
    {
        var d = World();
        d.Add(Action("bail", 43));
        d.Find("t1")!.With("effects", "bail");
        var point = CatalogBuilder.Build(d).ById[CatalogBuilder.TurnInPointId("admag")];
        Assert.True(point.BountyDesk);
        Assert.False(point.BuysPrisoners);
        Assert.Equal("Carry a wanted person here", point.Wants);
        Assert.DoesNotContain("Buys slaves", point.Gives);
    }

    [Fact]
    public void APrisonersOwnDialogueMakesNobodyATurnInPerson()   // a mod's "recruit a prisoner" dialogue, spoken only while imprisoned
    {
        var d = World();
        d.Add(Cond("jailed", 14)); d.Add(Action("sell", 50));
        d.Add(new QRecord("baker", "CHARACTER", "Baker /HNNAME/").With("faction", "hn").With("dialogue", "prisonertalk"));
        d.Add(new QRecord("prisonertalk", "DIALOGUE", "Recruit prisoner").With("conditions", "jailed", 1).With("lines", "p1"));
        d.Add(new QRecord("p1", "DIALOGUE_LINE", "").With("effects", "sell"));
        d.Add(new QRecord("sq-b", "SQUAD_TEMPLATE", "Bakers").With("leader", "baker"));
        d.Find("stack")!.With("residents", "sq-b");
        var cat = CatalogBuilder.Build(d);
        Assert.DoesNotContain(cat.Entries, e => e.Subject == "baker");
        Assert.False(cat.ById.ContainsKey(CatalogBuilder.TurnInPointId("stack")));
    }

    [Fact]
    public void APersonWithoutAFactionOfTheirOwnTakesTheirSquadsThenTheirTowns()
    {
        var d = World();
        d.Add(new QRecord("paladin", "CHARACTER", "Paladin").With("dialogue", "turnin"));              // no faction of their own
        d.Add(new QRecord("sq-p", "SQUAD_TEMPLATE", "Paladins").With("leader", "paladin").With("faction", "hn"));
        d.Add(new QRecord("blister", "TOWN", "Blister Hill").With("residents", "sq-p"));
        d.Add(new QRecord("monk", "CHARACTER", "Monk").With("dialogue", "turnin"));
        d.Add(new QRecord("sq-m", "SQUAD_TEMPLATE", "Monks").With("leader", "monk"));
        d.Add(new QRecord("temple", "TOWN", "Temple").With("residents", "sq-m").With("faction", "shek"));
        var hunted = Unique("heretic", "Heretic").With("bounty factions", "hn"); hunted.Ints["bounty amount"] = 3000; d.Add(hunted);
        var cat = CatalogBuilder.Build(d);
        Assert.Equal("hn", cat.ById["TurnIns:paladin:blister"].FactionId);
        Assert.Equal("shek", cat.ById["TurnIns:monk:temple"].FactionId);
        Assert.Equal([CatalogBuilder.TurnInPointId("blister")], cat.ById["Bounties:heretic"].TurnIns);   // the paladins pay the Holy Nation's bounties
    }

    [Fact]
    public void ADialogueThatCanCloseWithoutItsRewardIsNotTakenAsDoneWhenClosed()
    {
        var d = World();
        d.Add(new QRecord("refuse", "DIALOGUE_LINE", "").With("unlocks", "molltalk"));  // "No." opens something and closes this one
        d.Find("molltalk")!.With("lines", "refuse");
        Assert.False(CatalogBuilder.Build(d).Dialogues["molltalk"].ClosesAfterReward);
    }

    [Fact]
    public void ASlaverBuysSlavesButSellingThemToYouIsNotBuying()
    {
        var d = World();
        d.Add(Action("sellslaves", 41)); d.Add(Action("buyfree", 42));
        d.Add(new QRecord("slaver", "CHARACTER", "Slaver").With("faction", "hn").With("dialogue", "slaves"));
        d.Add(new QRecord("slaves", "DIALOGUE", "Slaves").With("lines", "s1"));
        d.Add(new QRecord("s1", "DIALOGUE_LINE", "").With("effects", "sellslaves"));
        d.Add(new QRecord("shop", "CHARACTER", "Slave Shop").With("faction", "hn").With("dialogue", "shopt"));
        d.Add(new QRecord("shopt", "DIALOGUE", "Buy").With("lines", "b1"));
        d.Add(new QRecord("b1", "DIALOGUE_LINE", "").With("effects", "buyfree"));
        d.Add(new QRecord("sq-sl", "SQUAD_TEMPLATE", "Slavers").With("leader", "slaver").With("squad", "shop"));
        d.Find("stack")!.With("residents", "sq-sl");
        var cat = CatalogBuilder.Build(d);
        Assert.True(cat.ById["TurnIns:slaver:stack"].BuysPrisoners);
        Assert.False(cat.ById["TurnIns:shop:stack"].BuysPrisoners);
    }
}
