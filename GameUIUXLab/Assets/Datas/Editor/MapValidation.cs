using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

[InitializeOnLoad]
public static class MapValidation
{
    private const string Active = "MapValidation.Active";
    private const string Legacy = "MapValidation.Legacy";
    private static int checks;
    private static IEnumerator routine;
    private static double deadline;
    static MapValidation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Active, false))
            {
                checks = 0; deadline = EditorApplication.timeSinceStartup + 60;
                routine = VerifyScene(); EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Legacy, false))
            {
                SessionState.SetBool(Legacy, false);
                EditorApplication.delayCall += BattleValidation.Run;
            }
        };
    }

    [MenuItem("Tools/Map/Validate Adventure")]
    private static void RunInEditor()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Run();
    }

    public static void Run()
    {
        try { VerifyModels(); RewardValidation.VerifyModels(); UpgradeValidation.VerifyModels(); ShopValidation.VerifyModels(); }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }
        EditorSceneManager.OpenScene("Assets/Scenes/CardGame.unity");
        SessionState.SetBool(Active, true); EditorApplication.isPlaying = true;
    }
    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Map validation timed out");
            if (routine.MoveNext()) return;
            Debug.Log($"MAP_SCENE_VALIDATION_OK: {checks} assertions passed.");
            EditorApplication.update -= Tick;
            SessionState.SetBool(Active, false); SessionState.SetBool(Legacy, Application.isBatchMode);
            EditorApplication.isPlaying = false;
        }
        catch (Exception error)
        {
            Debug.LogException(error); SessionState.SetBool(Active, false);
            EditorApplication.update -= Tick;
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorApplication.isPlaying = false;
        }
    }
    private static void Expect(bool value, string message)
    {
        checks++; if (!value) throw new InvalidOperationException("Map: " + message);
    }
    private static T Find<T>() where T : UnityEngine.Object =>
        UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
    private static void VerifyModels()
    {
        checks = 0;
        RunMapData data = AssetDatabase.LoadAssetAtPath<RunMapData>("Assets/Datas/Adventure/DefaultMap.asset");
        Expect(data != null && data.IsValid(), "default map configuration valid");
        Expect(data.Shop != null && data.Events.All(story => story.Choices.All(choice => choice.Shop == null)),
            "default map has a dedicated shop and no shop events");
        BattleRewardData eliteRewards = data.Elites[0].Rewards;
        RelicData[] elitePool = eliteRewards.RelicPool.Where(relic => relic != null).Distinct().ToArray();
        Expect(elitePool.Length == 4 && data.Treasure.TreasureRelicRewards == eliteRewards,
            "the default chest and elite encounters share four distinct relics");
        Expect(eliteRewards.CreateOffer(new System.Random(3), elitePool.Skip(1).ToArray()).Relic == elitePool[0]
            && eliteRewards.CreateOffer(new System.Random(3), elitePool).Relic == null,
            "the shared pool skips owned relics and handles an exhausted pool");
        var drawnRelics = Enumerable.Range(0, 16)
            .Select(seed => eliteRewards.CreateOffer(new System.Random(seed)).Relic).ToArray();
        Expect(elitePool.All(drawnRelics.Contains), "each relic can be drawn from the shared pool");
        bool sawElite = false;
        bool sawFourthFloorRest = false;
        for (int seed = 0; seed < 16; seed++)
        {
            RunMap map = RunMapGenerator.Generate(data, seed);
            Expect(map.Rows == 12, "every route has twelve floors including the boss");
            Expect(map.Nodes.Where(n => n.Row == 5).Count() == 3
                && map.Nodes.All(n => (n.Row == 5) == (n.Type == MapNodeType.Treasure)),
                "treasure appears on every sixth-floor node and nowhere else");
            foreach (MapNode start in map.Nodes.Where(n => n.Row == 0))
                VerifyRoutes(map, start, 1, 0, data.TreasureFloor, elitePool.Length);
            Expect(map.Nodes.Count == (data.Rows - 1) * 3 + 1, "node count");
            Expect(map.Nodes.All(n => n.Type != MapNodeType.Elite || n.Row + 1 >= 5), "no elites before floor five");
            Expect(map.Nodes.All(n => n.Type != MapNodeType.Rest || n.Row + 1 >= 4), "no rest before floor four");
            Expect(map.Nodes.Where(n => n.Row == map.Rows - 2).All(n => n.Type == MapNodeType.Rest), "rest before boss");
            var shops = map.Nodes.Where(n => n.Type == MapNodeType.Shop).ToArray();
            Expect(shops.Length == 1, "one shop per default map");
            MapNode shop = shops[0];
            Expect(shop.Row + 1 >= 4 && shop.Row < map.Rows - 2 && shop.Row != data.TreasureRow
                && !shop.IsUnknown && !shop.IsCombat && shop.Event == null && shop.Shop == data.Shop,
                "visible dedicated shop starts on floor four and leaves reserved floors intact");
            sawElite |= map.Nodes.Any(n => n.Type == MapNodeType.Elite);
            sawFourthFloorRest |= map.Nodes.Any(n => n.Row == 3 && n.Type == MapNodeType.Rest);
            Expect(map.Nodes.All(n => n.Outgoing.All(id => map.Find(id).Row == n.Row + 1)),
                "edges advance one floor without cycles");
            Expect(map.Nodes.Where(n => n.Type is MapNodeType.Rest or MapNodeType.Elite or MapNodeType.Shop)
                .All(n => n.Outgoing.All(id => map.Find(id).Type != n.Type)),
                "no path connects two rest, elite or shop nodes of the same type");
            var reachable = map.Nodes.Where(n => n.Row == 0).Select(n => n.Id).ToList();
            for (int row = 0; row < data.Rows - 1; row++)
                foreach (MapNode node in map.Nodes.Where(n => n.Row == row && reachable.Contains(n.Id)))
                    foreach (int id in node.Outgoing) if (!reachable.Contains(id)) reachable.Add(id);
            Expect(reachable.Count == map.Nodes.Count, "every node reachable");
            Expect(!map.TryEnter(-1) && !map.TryEnter(map.Nodes.Last().Id), "cannot skip floors");
            while (!map.IsComplete)
            {
                MapNode node = map.Nodes.First(n => map.CanEnter(n.Id));
                Expect(map.TryEnter(node.Id) && !map.TryEnter(node.Id), "one active node locks other selections");
                Expect(map.CompleteActiveNode() && !map.CompleteActiveNode(), "completion applies once");
                Expect(!map.CanEnter(node.Id), "cannot replay completed node");
            }
            Expect(map.Nodes.Count(n => n.Completed) == data.Rows && !map.Nodes.Any(n => map.CanEnter(n.Id)),
                "one node per row and boss ends route");
        }
        Expect(sawElite && sawFourthFloorRest, "elite and fourth-floor rest both reachable across seeds");
        RunMap first = RunMapGenerator.Generate(data, 42);
        RunMap same = RunMapGenerator.Generate(data, 42);
        Expect(Signature(first) == Signature(same), "seed reproduces graph and encounters");
        first.TryEnter(first.Nodes[0].Id); first.CancelActiveNode();
        Expect(first.CanEnter(first.Nodes[0].Id), "failed entry can be retried without consuming node");
        var invalid = ScriptableObject.CreateInstance<MapEventData>();
        invalid.Choices = new[] { new MapEventChoice { Label = "유료", GoldCost = 10 } };
        Expect(!invalid.IsValid(), "events require a free way to leave");
        invalid.Choices = new[] { new MapEventChoice { Label = "떠난다" } };
        Expect(invalid.IsValid(), "free event choice valid");
        invalid.Choices[0].HealthCost = -1;
        Expect(!invalid.IsValid(), "negative event costs rejected");
        UnityEngine.Object.DestroyImmediate(invalid);
        Debug.Log($"MAP_MODEL_VALIDATION_OK: {checks} assertions passed.");
    }
    private static string Signature(RunMap map) => string.Join("|", map.Nodes.Select(n =>
        $"{n.Id}:{n.Type}:{n.IsUnknown}:{n.Encounter?.name}:{n.Event?.name}:{string.Join(",", n.Outgoing)}"));

    private static void VerifyRoutes(RunMap map, MapNode node, int visits, int treasures, int treasureFloor,
        int relicPoolSize, int elites = 0)
    {
        if (node.Type == MapNodeType.Elite) elites++;
        if (node.Type == MapNodeType.Treasure)
        {
            treasures++;
            Expect(visits == treasureFloor, "every possible route reaches treasure on its configured visit");
        }
        if (node.Outgoing.Count == 0)
            Expect(visits == map.Rows && treasures == 1 && node.Type == MapNodeType.Boss
                && elites + treasures <= relicPoolSize,
                "every route reaches the boss and has enough distinct relics for its chest and elite rewards");
        foreach (int id in node.Outgoing)
            VerifyRoutes(map, map.Find(id), visits + 1, treasures, treasureFloor, relicPoolSize, elites);
    }

    private static IEnumerator VerifyScene()
    {
        yield return null;
        RunManager run = Find<RunManager>();
        BattleManager battle = Find<BattleManager>();
        AdventureController adventure = Find<AdventureController>();
        UIScreenFlowController flow = Find<UIScreenFlowController>();
        var configObject = new SerializedObject(run);
        var config = UnityEngine.Object.Instantiate((RunMapData)configObject.FindProperty("mapData").objectReferenceValue);
        config.UseFixedSeed = true; config.Seed = 42;
        config.UnknownBattlePercent = 0; // Event-choice checks use deterministic event outcomes.
        var paidEvent = ScriptableObject.CreateInstance<MapEventData>();
        paidEvent.Title = "여행자의 거래";
        paidEvent.Description = "여행자가 카드를 팝니다.";
        paidEvent.Choices = new[] {
            new MapEventChoice { Label = "카드를 구매한다", GoldCost = 25, Card = config.Shop.CardPool[0] },
            new MapEventChoice { Label = "지나간다" }
        };
        config.Events = new[] { paidEvent };
        configObject.FindProperty("mapData").objectReferenceValue = config;
        configObject.ApplyModifiedPropertiesWithoutUndo();
        Button MenuButton(string name) => UnityEngine.Object
            .FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(button => button.name == name && button.transform.parent?.parent?.name == "FrontEnd");
        int version = run.RunVersion;
        GameObject hud = Find<RunHUD>().gameObject;
        Expect(!hud.activeSelf, "Run HUD starts hidden on the title");
        MenuButton("SettingsButton").onClick.Invoke();
        Expect(MenuButton("DisplayMode").gameObject.activeInHierarchy && run.RunVersion == version,
            "Settings opens without starting a run");
        Expect(flow.TryBackFromTitleMenu() && MenuButton("Play").gameObject.activeInHierarchy,
            "Back returns from settings to the title");
        MenuButton("Play").onClick.Invoke();
        Expect(MenuButton("NormalMode").gameObject.activeInHierarchy && run.RunVersion == version && !hud.activeSelf,
            "Play opens mode selection without starting a run");
        Expect(!MenuButton("ComingSoon1").interactable && !MenuButton("ComingSoon2").interactable,
            "Unfinished modes are disabled");
        MenuButton("NormalMode").onClick.Invoke();
        Button confirm = MenuButton("ConfirmCharacter");
        Expect(confirm.gameObject.activeInHierarchy && run.RunVersion == version && !hud.activeSelf,
            "Normal opens character selection without starting a run");
        TMP_Text relicEffect = confirm.transform.parent.Find("RelicEffect").GetComponent<TMP_Text>();
        Expect(relicEffect.text == run.PlayerData.StartingRelic.GetEffectDescription(),
            "Character selection shows the configured starting relic effect");
        Expect(flow.TryBackFromTitleMenu() && MenuButton("NormalMode").gameObject.activeInHierarchy,
            "Back returns from character selection to modes");
        MenuButton("NormalMode").onClick.Invoke();
        confirm.onClick.Invoke();
        Expect(flow.IsMap && run.HasMap && battle.State == BattleState.None && run.RunVersion == version + 1
            && hud.activeInHierarchy,
            "Confirming the character starts one run and opens the map");
        Transform graph = Find<RunMapUI>().transform.Find("MapViewport/Graph");
        Expect(graph.Find("MapPaths")?.GetComponent<MaskableGraphic>() != null && graph.Find("Path") == null,
            "The map draws all route dashes through a single masked graphic");
        foreach (MapNode node in run.Map.Nodes.Where(n => n.Row < run.Map.Rows - 1))
        {
            var rect = NodeButton(node.Id).GetComponent<RectTransform>();
            var above = NodeButton(node.Outgoing[0]).GetComponent<RectTransform>();
            Expect(above.anchoredPosition.y - rect.anchoredPosition.y > rect.sizeDelta.y,
                "twelve-floor node buttons do not overlap");
        }
        Expect(run.CurrentEncounter == null && run.Gold == 0 && run.MasterDeck.Cards.Count == 10, "fresh run resources");
        VerifyRelicBar(Find<RunMapUI>().transform, run);
        Expect(!Find<Player>().gameObject.activeInHierarchy && battle.Enemies.Count == 0, "map hides combat world");
        VerifyShopNode(run, adventure, flow);
        config.Shop = null; // Keep the regular event and battle scenarios focused on their own paths.
        adventure.BeginRun();
        RunMap originalMap = run.Map;
        battle.StartBattle();
        Expect(battle.State == BattleState.None, "battle cannot start without a selected combat node");
        yield return null;
        var mapUI = Find<RunMapUI>();
        UIUpdateValidation.VerifyMap(mapUI, run);
        VerifyMapHealth(mapUI, run.PlayerStatus);
        run.PlayerStatus.TakeDamage(7);
        VerifyMapHealth(mapUI, run.PlayerStatus);
        run.PlayerStatus.Heal(7);
        VerifyMapHealth(mapUI, run.PlayerStatus);
        Capture("map-preview.png");
        var previewScroll = Find<RunMapUI>().GetComponentInChildren<ScrollRect>(true);
        previewScroll.verticalNormalizedPosition = 1;
        yield return null;
        Expect(previewScroll.verticalNormalizedPosition > .99f, "map can scroll to the boss and rest floor");
        Capture("map-upper-preview.png");
        previewScroll.verticalNormalizedPosition = 0;
        yield return null;

        MapNode story = run.Map.Nodes.Single(n => n.Row == 1 && n.Type == MapNodeType.Event);
        MapNode entry = run.Map.Nodes.First(n => n.Row == 0 && n.Column == story.Column);
        Button locked = NodeButton(run.Map.Nodes.Last().Id);
        Expect(!locked.interactable, "future floor button disabled");
        locked.onClick.Invoke();
        Expect(run.Map.ActiveNode == null, "forced click still cannot skip route");
        NodeButton(entry.Id).onClick.Invoke();
        Expect(flow.IsPlaying && battle.State == BattleState.PlayerTurn && run.Map.ActiveNode == entry,
            "node click starts selected encounter");
        var playHud = Find<PlayHUD>();
        UIUpdateValidation.VerifyHUD(playHud, run);
        var turnLabel = (TMP_Text)new SerializedObject(playHud).FindProperty("turnText").objectReferenceValue;
        VerifyRelicBar(turnLabel.transform.parent, run);
        yield return null;
        var shortcuts = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None);
        Button mapShortcut = shortcuts.Single(b => b.name == (flow.HasCommonHUD ? "MapButton" : "OpenMapPreview"));
        Button deckShortcut = shortcuts.Single(b => b.name == (flow.HasCommonHUD ? "DeckButton" : "OpenDeck"));
        if (flow.HasCommonHUD)
            Expect(mapShortcut.transform.IsChildOf(Find<RunHUD>().transform)
                && deckShortcut.transform.IsChildOf(Find<RunHUD>().transform), "map and deck shortcuts belong to common HUD");
        else Expect(mapShortcut.GetComponentInChildren<AdventureShortcutIcon>().ShowMap
            && !deckShortcut.GetComponentInChildren<AdventureShortcutIcon>().ShowMap,
            "battle shows distinct map and card shortcut icons");
        int turn = battle.Turn;
        run.PlayerStatus.TakeDamage(4);
        mapShortcut.onClick.Invoke();
        VerifyMapHealth(mapUI, run.PlayerStatus);
        var previewGold = MapGoldText();
        Expect(previewGold.gameObject.activeInHierarchy && previewGold.text.EndsWith(run.Gold.ToString()),
            "the combat map preview shows the current wallet");
        MapNodeIcon currentIcon = NodeButton(entry.Id).GetComponentInChildren<MapNodeIcon>();
        Expect(flow.IsMapPreviewOpen && flow.IsPlaying && !flow.IsMap && Time.timeScale == 0
            && currentIcon.Available && !NodeButton(entry.Id).interactable,
            "map preview pauses the battle and marks the current node without making it selectable");
        var timer = Find<RunTimer>();
        float pausedTime = timer.PlayTime;
        NodeButton(story.Id).onClick.Invoke();
        battle.EndPlayerTurn();
        deckShortcut.onClick.Invoke();
        yield return null;
        Expect(timer.PlayTime == pausedTime && !flow.IsDeckOpen && run.Map.ActiveNode == entry
            && battle.Turn == turn && battle.State == BattleState.PlayerTurn,
            "map preview blocks travel, turn changes and overlapping deck while the timer is paused");
        UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Single(b => b.name == "CloseMapPreview").onClick.Invoke();
        Expect(!flow.IsMapPreviewOpen && flow.IsPlaying && battle.CanPlayCards && Time.timeScale == 1,
            "close button resumes the same battle");
        yield return null;
        mapShortcut.onClick.Invoke();
        Expect(flow.TryCloseMapPreview() && battle.CanPlayCards && run.Map.ActiveNode == entry,
            "escape dismissal also resumes the same turn");
        Expect(run.CurrentEncounter == entry.Encounter && Find<Player>().gameObject.activeInHierarchy,
            "node encounter and world enabled");
        run.PlayerStatus.Heal(4);
        foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
        while (!flow.IsResult) yield return null;
        Expect(battle.State == BattleState.Victory && battle.HasPendingCardReward && entry.Completed,
            "victory completes node and awaits reward");
        Expect(!adventure.SelectNode(story.Id), "cannot leave result before reward");
        battle.StartNextBattle();
        Expect(!flow.IsMap, "pending reward blocks return");
        BattleRewardUI rewardScreen = Find<BattleRewardUI>();
        Transform rewardSummary = rewardScreen.transform.Find("RewardSummary");
        Expect(!rewardSummary.Find("RewardRelic").gameObject.activeSelf, "Normal victories hide the relic row");
        Expect(!rewardScreen.transform.Find("TitleButton").gameObject.activeInHierarchy,
            "Victory rewards hide the return-to-title button");
        Expect(rewardScreen.transform.Find("RewardBackdrop").gameObject.activeInHierarchy
            && Find<Player>().gameObject.activeInHierarchy, "The victory reward overlay leaves the player visible behind it");
        rewardSummary.Find("OpenCardReward").GetComponent<Button>().onClick.Invoke();
        rewardScreen.transform.Find("BackToRewards").GetComponent<Button>().onClick.Invoke();
        Expect(rewardSummary.gameObject.activeInHierarchy && battle.HasPendingCardReward,
            "Returning to the reward list keeps the card offer pending");
        ClaimCard();
        int gold = run.Gold; int hp = run.PlayerStatus.CurrentHp; int deck = run.MasterDeck.Cards.Count;
        NextButton().onClick.Invoke();
        Expect(flow.IsMap && battle.State == BattleState.None && ReferenceEquals(originalMap, run.Map),
            "reward return keeps same map and does not auto-start battle");
        Expect(NodeButton(entry.Id).GetComponentInChildren<MapNodeIcon>().Completed,
            "cached node icon updates its visited state after battle");
        Expect(run.Gold == gold && run.PlayerStatus.CurrentHp == hp && run.MasterDeck.Cards.Count == deck,
            "resources persist on map");
        Expect(MapGoldText().text.EndsWith(gold.ToString()),
            "the map shows the gold claimed in the previous battle");
        Expect(!adventure.SelectNode(entry.Id), "completed node cannot replay");
        yield return null;
        NodeButton(story.Id).onClick.Invoke();
        Expect(flow.IsEvent && battle.Enemies.Count == 0 && adventure.CurrentEvent == story.Event,
            "event node opens event screen");
        var eventUI = new SerializedObject(Find<MapEventUI>());
        Button paid = (Button)eventUI.FindProperty("choiceButtons").GetArrayElementAtIndex(0).objectReferenceValue;
        Expect(!paid.interactable && !adventure.ChooseEvent(0), "unaffordable choice disabled and guarded");
        flow.ShowPauseScreen(); Expect(flow.IsPaused, "event can pause");
        flow.ResumeGame(); Expect(flow.IsEvent && adventure.CurrentEvent == story.Event, "resume returns to event");
        yield return null;
        Capture("event-preview.png");
        Button leave = (Button)eventUI.FindProperty("choiceButtons").GetArrayElementAtIndex(1).objectReferenceValue;
        leave.onClick.Invoke(); leave.onClick.Invoke();
        Expect(adventure.EventResolved && story.Completed && run.Gold == gold, "free choice completes once");
        ((Button)eventUI.FindProperty("continueButton").objectReferenceValue).onClick.Invoke();
        Expect(flow.IsMap, "event confirmation returns to map");
        flow.ShowPauseScreen(); flow.ResumeGame();
        Expect(flow.IsMap && battle.State == BattleState.None, "map pause resumes map");

        adventure.BeginRun();
        Expect(!ReferenceEquals(originalMap, run.Map) && run.Map.Nodes.All(n => !n.Completed)
            && run.Gold == 0 && run.MasterDeck.Cards.Count == 10, "new run resets progress and resources");
        run.AddGold(100); run.PlayerStatus.TakeDamage(20);
        int completed = 0;
        int treasuresOpened = 0;
        bool rested = false;
        bool paidForCard = false;
        while (!run.IsRunComplete)
        {
            MapNode node;
            node = run.Map.Nodes.Where(n => run.Map.CanEnter(n.Id))
                .OrderBy(n => n.Type == MapNodeType.Event ? 0 : n.Type == MapNodeType.Rest ? 1 : 2).First();
            yield return null;
            NodeButton(node.Id).onClick.Invoke();
            if (node.IsCombat)
            {
                foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
                while (!flow.IsResult) yield return null;
                Expect(battle.HasPendingCardReward, "all combat node types award rewards");
                Expect(node.Type == MapNodeType.Elite ? battle.HasPendingRelicReward : !battle.HasPendingRelicReward,
                    "only elite victories offer a relic on the default route");
                ClaimCard();
                NextButton().onClick.Invoke();
            }
            else
            {
                int beforeGold = run.Gold; int beforeHp = run.PlayerStatus.CurrentHp;
                int beforeDeck = run.MasterDeck.Cards.Count;
                int beforeRelics = run.Relics.Count;
                MapEventChoice choice = adventure.CurrentEvent.Choices[0];
                Expect(adventure.ChooseEvent(0), "affordable event choice accepted");
                Expect(!adventure.ChooseEvent(0), "event effects cannot duplicate");
                Expect(run.Gold == beforeGold - choice.GoldCost + choice.GoldGain, "event gold costs and gains exact");
                Expect(run.MasterDeck.Cards.Count == beforeDeck + (choice.Card != null ? 1 : 0), "event card reward persists");
                if (node.Type == MapNodeType.Rest)
                {
                    rested = true;
                    Expect(run.PlayerStatus.CurrentHp == Math.Min(run.PlayerStatus.MaxHp, beforeHp + run.PlayerStatus.MaxHp * 30 / 100), "campfire heals persistent HP");
                }
                if (choice.Card != null) paidForCard = true;
                if (node.Type == MapNodeType.Treasure)
                {
                    treasuresOpened++;
                    Expect(run.Relics.Count == beforeRelics && adventure.TryClaimTreasureRelic(),
                        "The treasure relic must be claimed separately");
                    Expect(completed == config.TreasureRow && run.Gold == beforeGold + 25
                        && run.Relics.Count == beforeRelics + 1,
                        "sixth clicked node grants treasure gold and one unowned relic");
                }
                adventure.ReturnFromEvent();
            }
            completed++;
            Expect(flow.IsMap && run.Map.LastCompletedNode == node && run.Map.ActiveNode == null,
                "node resolves back to map");
        }
        Expect(completed == config.Rows && rested && treasuresOpened == 1,
            "twelve-node route includes rest and exactly one treasure");
        Expect(run.Map.Nodes.Count(n => n.Completed) == config.Rows && !run.Map.Nodes.Any(n => run.Map.CanEnter(n.Id)),
            "boss ends route without replayable nodes");
        // 상인 노드가 선택된 경로에 없을 수도 있으므로 별도로 구매 경로를 확인합니다.
        if (!paidForCard)
        {
            adventure.BeginRun(); run.AddGold(100);
            MapNode merchant = run.Map.Nodes.Single(n => n.Row == 1 && n.Type == MapNodeType.Event);
            MapNode firstNode = run.Map.Nodes.First(n => n.Row == 0 && n.Column == merchant.Column);
            adventure.SelectNode(firstNode.Id);
            foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
            while (!flow.IsResult) yield return null;
            ClaimCard(); battle.StartNextBattle(); adventure.SelectNode(merchant.Id);
            int beforeGold = run.Gold, beforeDeck = run.MasterDeck.Cards.Count;
            Expect(adventure.ChooseEvent(0) && run.Gold == beforeGold - 25
                && run.MasterDeck.Cards.Count == beforeDeck + 1, "merchant exchanges gold for a card");
            adventure.ReturnFromEvent();
        }

        var upgradeChecks = UpgradeValidation.VerifyScene(config);
        while (upgradeChecks.MoveNext()) yield return upgradeChecks.Current;
        var defaultMap = AssetDatabase.LoadAssetAtPath<RunMapData>("Assets/Datas/Adventure/DefaultMap.asset");
        config.Events = new[] { MapSetup.FindEvent(defaultMap, "Shrine") };
        adventure.BeginRun();
        MapNode shrine = run.Map.Nodes.Single(n => n.Row == 1 && n.Type == MapNodeType.Event);
        adventure.SelectNode(run.Map.Nodes.First(n => n.Row == 0 && n.Column == shrine.Column).Id);
        foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
        while (!flow.IsResult) yield return null;
        ClaimCard(); battle.StartNextBattle();
        run.PlayerStatus.ResetBlock();
        run.PlayerStatus.TakeDamage(run.PlayerStatus.CurrentHp - 6);
        adventure.SelectNode(shrine.Id);
        int goldBeforeShrine = run.Gold;
        Expect(!adventure.CanChooseEvent(0) && !adventure.ChooseEvent(0)
            && run.PlayerStatus.CurrentHp == 6 && run.Gold == goldBeforeShrine,
            "HP-cost event cannot kill player or charge a rejected choice");
        Expect(adventure.ChooseEvent(1) && run.PlayerStatus.CurrentHp == 14,
            "healing event applies max-HP percentage correctly");
        adventure.ReturnFromEvent();

        adventure.BeginRun();
        adventure.SelectNode(run.Map.Nodes.First(n => n.Row == 0).Id);
        MapNode failed = run.Map.ActiveNode;
        run.PlayerStatus.TakeDamage(int.MaxValue);
        Expect(battle.State == BattleState.Defeat && !failed.Completed && run.Gold == 0, "defeat grants no map progress or reward");
        Expect(run.PlayerStatus.CurrentHp == 0 && battle.HpRestoredByRelics == 0, "Battle-end healing does not revive a defeated player");
        adventure.ReturnToMap();
        Expect(!flow.IsMap && !adventure.SelectNode(run.Map.Nodes.Last().Id), "defeat cannot resume route");
        flow.ShowTitleScreen();
        adventure.BeginRun();
        Expect(flow.IsMap && run.PlayerStatus.CurrentHp == run.PlayerStatus.MaxHp && run.Gold == 0,
            "new game after defeat works");
        config.UnknownBattlePercent = 100;
        adventure.BeginRun();
        MapNode mystery = run.Map.Nodes.Single(n => n.Row == 1 && n.IsUnknown);
        MapNode approach = run.Map.Nodes.Single(n => n.Row == 0 && n.Column == mystery.Column);
        var mysteryIcon = NodeButton(mystery.Id).GetComponentInChildren<MapNodeIcon>();
        Expect(mysteryIcon.Unknown && mystery.Label == "미지의 장소", "mystery battle hidden before entry");
        adventure.SelectNode(approach.Id);
        foreach (var enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
        while (!flow.IsResult) yield return null;
        ClaimCard(); battle.StartNextBattle();
        Expect(adventure.SelectNode(mystery.Id) && flow.IsPlaying && battle.State == BattleState.PlayerTurn,
            "question-mark battle enters normal combat");
        foreach (var enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
        while (!flow.IsResult) yield return null;
        ClaimCard(); battle.StartNextBattle();
        Expect(mystery.Completed && !NodeButton(mystery.Id).GetComponentInChildren<MapNodeIcon>().Unknown,
            "resolved mystery reveals visited battle icon");
        var scroll = Find<RunMapUI>().GetComponentInChildren<ScrollRect>(true);
        Expect(scroll != null && scroll.vertical && !scroll.horizontal && scroll.content.rect.height > scroll.viewport.rect.height,
            "map uses a vertical scroll viewport with spacious rows");
        var relicChecks = VerifyRelics(run, adventure, battle, flow);
        while (relicChecks.MoveNext()) yield return relicChecks.Current;
        VerifyStrikeRelic(config, run, adventure, battle);
        var eliteChecks = VerifyEliteRelicReward(run, adventure, battle, flow);
        while (eliteChecks.MoveNext()) yield return eliteChecks.Current;
        UnityEngine.Object.Destroy(config);
        UnityEngine.Object.Destroy(paidEvent);
    }

    private static IEnumerator VerifyRelics(RunManager run, AdventureController adventure, BattleManager battle, UIScreenFlowController flow)
    {
        RelicData crest = AssetDatabase.LoadAssetAtPath<RelicData>("Assets/Datas/Relics/WarriorCrest.asset");
        RelicData talisman = AssetDatabase.LoadAssetAtPath<RelicData>("Assets/Datas/Relics/WornTalisman.asset");
        adventure.BeginRun();
        Expect(crest != null && talisman != null && run.Relics.SequenceEqual(new[] { crest }),
            "The warrior starts with its configured relic");
        Expect(crest.GetEffectDescription() == "전투 종료 시 체력을 최대 6 회복합니다.",
            "The warrior relic describes its battle-end trigger");
        MapNode treasure = run.Map.Nodes.First(node => node.Type == MapNodeType.Treasure);
        foreach (MapNode previous in run.Map.Nodes.Where(node => node.Row < treasure.Row && node.Column == treasure.Column))
        {
            Expect(run.TryEnterMapNode(previous.Id), "The route reaches the treasure");
            run.CompleteStage();
        }
        foreach (RelicData relic in treasure.Event.TreasureRelicRewards.RelicPool.Where(relic => relic != talisman))
            Expect(run.TryAddRelic(relic), "The test leaves only the talisman eligible at the chest");
        int beforeRelics = run.Relics.Count;
        Expect(adventure.SelectNode(treasure.Id), "The treasure opens its event screen");
        Transform eventScreen = Find<MapEventUI>().transform;
        Button open = eventScreen.Find("TreasureChest").GetComponent<Button>();
        Sprite closedSprite = open.image.sprite;
        Button mapButton = eventScreen.Find("TreasureContinue").GetComponent<Button>();
        Expect(!mapButton.gameObject.activeSelf, "The map button stays hidden until the chest opens");
        Expect(adventure.CurrentEvent.Choices.Length == 1 && open.gameObject.activeInHierarchy && open.interactable
            && closedSprite != null && !eventScreen.Find("Choice0").gameObject.activeSelf
            && !eventScreen.Find("Choice1").gameObject.activeSelf && !eventScreen.Find("Choice2").gameObject.activeSelf,
            "The treasure presents one open action");
        Expect(!eventScreen.Find("Title").gameObject.activeSelf && !eventScreen.Find("Description").gameObject.activeSelf
            && !eventScreen.Find("Status").gameObject.activeSelf && !eventScreen.Find("EventContentPanel").gameObject.activeSelf,
            "The chest event hides its title and narrative text");
        Transform relicIcon = eventScreen.Find("TreasureRelicIcon");
        Expect(!relicIcon.gameObject.activeSelf, "The closed treasure hides the relic icon");
        int gold = run.Gold;
        open.onClick.Invoke();
        Expect(adventure.EventResolved && run.Gold == gold + 25
            && run.Relics.Count == beforeRelics && !run.Relics.Contains(talisman)
            && adventure.EventResult.Contains("골드 +25") && adventure.PendingTreasureRelic == talisman,
            "Opening the treasure awards gold and reveals an unclaimed relic");
        Expect(!open.interactable && open.image.sprite != null && open.image.sprite != closedSprite,
            "Opening the chest switches its artwork and disables the open action");
        Expect(talisman.Icon != null && relicIcon.gameObject.activeInHierarchy
            && relicIcon.GetComponent<Image>().sprite == talisman.Icon, "The open treasure shows the awarded relic icon");
        var relicTarget = relicIcon.GetComponent<RelicTooltipTarget>();
        Transform relicTooltip = eventScreen.Find("RelicOfferTooltip");
        relicTarget.OnPointerEnter(null);
        Expect(relicTooltip.gameObject.activeInHierarchy
            && relicTooltip.Find("Description").GetComponent<TMP_Text>().text == talisman.GetEffectDescription(),
            "Hovering the treasure icon explains the relic effect");
        relicTarget.OnPointerExit(null);
        Expect(!relicTooltip.gameObject.activeSelf, "Leaving the treasure icon hides the tooltip");
        Expect(mapButton.gameObject.activeInHierarchy && !eventScreen.Find("Continue").gameObject.activeSelf,
            "The open chest uses the centered map button while the relic is unclaimed");
        mapButton.onClick.Invoke();
        Button chestNode = NodeButton(treasure.Id);
        Expect(flow.IsMap && chestNode.interactable && adventure.ReopenableTreasure == treasure,
            "Leaving an unclaimed relic makes the completed chest selectable");
        chestNode.onClick.Invoke();
        Expect(flow.IsEvent && open.gameObject.activeInHierarchy && !open.interactable
            && relicIcon.gameObject.activeInHierarchy && run.Gold == gold + 25 && run.Relics.Count == beforeRelics,
            "Revisiting restores the open chest and unclaimed relic without duplicating gold");
        relicIcon.GetComponent<Button>().onClick.Invoke();
        Expect(run.Relics.Count == beforeRelics + 1 && run.Relics.Contains(talisman) && !relicIcon.gameObject.activeSelf,
            "Clicking the relic adds it to the run and hides its icon");
        Expect(!adventure.ChooseEvent(0) && !adventure.TryClaimTreasureRelic() && run.Gold == gold + 25,
            "The treasure cannot grant rewards twice");
        Expect(mapButton.gameObject.activeInHierarchy, "Claiming the relic keeps the map button visible");
        mapButton.onClick.Invoke();
        Expect(adventure.PendingTreasureRelic == null && !adventure.SelectNode(treasure.Id),
            "Returning from the treasure clears its result and the opened treasure cannot be revisited");
        VerifyRelicBar(Find<RunMapUI>().transform, run);

        int combats = 0;
        while (!run.IsRunComplete && combats < 2)
        {
            MapNode next = run.Map.Nodes.Where(node => run.Map.CanEnter(node.Id))
                .OrderBy(node => node.IsCombat ? 0 : 1).First();
            if (!next.IsCombat)
            {
                Expect(run.TryEnterMapNode(next.Id), "The route continues after treasure");
                run.CompleteStage();
                continue;
            }
            Expect(adventure.SelectNode(next.Id) && battle.Turn == 1 && run.PlayerStatus.CurrentBlock == 10,
                "The talisman's four block stacks with the badge's six block on the first combat turn");
            if (combats == 0)
            {
                battle.EndPlayerTurn();
                while (battle.State == BattleState.EnemyTurn) yield return null;
                Expect(battle.Turn == 2 && run.PlayerStatus.CurrentBlock == 0,
                    "The talisman does not trigger on the second turn");
            }
            int missingHp = combats == 0 ? 2 : 10;
            run.PlayerStatus.ResetBlock();
            run.PlayerStatus.Heal(run.PlayerStatus.MaxHp);
            run.PlayerStatus.TakeDamage(missingHp);
            foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
            while (!flow.IsResult) yield return null;
            battle.CheckBattleEnd();
            int expectedHealing = combats == 0 ? 2 : 6;
            Expect(battle.HpRestoredByRelics == expectedHealing
                && run.PlayerStatus.CurrentHp == run.PlayerStatus.MaxHp - missingHp + expectedHealing,
                "Warrior battle-end healing applies once for up to six HP");
            ClaimCard();
            NextButton().onClick.Invoke();
            combats++;
        }
        Expect(combats == 2, "The talisman also applies in the following combat");
        adventure.BeginRun();
        Expect(run.Relics.SequenceEqual(new[] { crest }), "A new run replaces acquired relics with the starter relic");
        VerifyRelicBar(Find<RunMapUI>().transform, run);
    }

    private static void VerifyStrikeRelic(RunMapData config, RunManager run, AdventureController adventure, BattleManager battle)
    {
        var defaultMap = AssetDatabase.LoadAssetAtPath<RunMapData>("Assets/Datas/Adventure/DefaultMap.asset");
        var smith = defaultMap.Events.Single(data => data.name == "Smith");
        var hammer = AssetDatabase.LoadAssetAtPath<RelicData>("Assets/Datas/Relics/SmithHammer.asset");
        var strike = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Datas/CardDis/ATK.asset");
        var bash = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Datas/Rewards/Bash.asset");
        config.Events = new[] { smith };
        config.UnknownBattlePercent = 0;
        adventure.BeginRun();
        Expect(strike.Base.GetDescription(run.PlayerStatus) == "피해를 6 줍니다.", "Strike starts at its base damage");

        MapNode eventNode = run.Map.Nodes.Single(node => node.Row == 1 && node.Event == smith);
        MapNode approach = run.Map.Nodes.Single(node => node.Row == 0 && node.Column == eventNode.Column);
        Expect(run.TryEnterMapNode(approach.Id), "Route reaches the smith");
        run.CompleteStage();
        Expect(adventure.SelectNode(eventNode.Id), "The smith event opens");
        int choice = Array.FindIndex(smith.Choices, option => option.Relic == hammer);
        Expect(hammer != null && choice >= 0, "The smith offers the hammer relic");
        Find<MapEventUI>().transform.Find("Choice" + choice).GetComponent<Button>().onClick.Invoke();
        Expect(adventure.EventResolved && run.Relics.Contains(hammer) && !adventure.ChooseEvent(choice),
            "The smith grants the hammer once");
        adventure.ReturnFromEvent();
        VerifyRelicBar(Find<RunMapUI>().transform, run);

        foreach (CardInstance card in run.MasterDeck.Cards.ToArray()) run.MasterDeck.RemoveCard(card);
        var upgradedStrike = new CardInstance(strike);
        upgradedStrike.TryUpgrade();
        run.MasterDeck.AddCard(new CardInstance(strike));
        run.MasterDeck.AddCard(upgradedStrike);
        run.MasterDeck.AddCard(new CardInstance(bash));

        MapNode next = run.Map.Nodes.First(node => run.Map.CanEnter(node.Id));
        while (!next.IsCombat)
        {
            Expect(run.TryEnterMapNode(next.Id), "The route continues after the smith");
            run.CompleteStage();
            next = run.Map.Nodes.First(node => run.Map.CanEnter(node.Id));
        }
        Expect(adventure.SelectNode(next.Id), "Combat starts after acquiring the hammer");
        CardUI[] hand = UnityEngine.Object.FindObjectsByType<CardUI>(FindObjectsSortMode.None)
            .Where(view => view.CardInstance != null).ToArray();
        CardUI basic = hand.Single(view => view.CardInstance.CardData == strike && !view.CardInstance.IsUpgraded);
        string Description(CardUI view) =>
            ((TMP_Text)new SerializedObject(view).FindProperty("descriptionText").objectReferenceValue).text;
        Expect(Description(basic) == "피해를 9 줍니다."
            && Description(hand.Single(view => view.CardInstance.IsUpgraded)) == "피해를 12 줍니다."
            && Description(hand.Single(view => view.CardInstance.CardData == bash)).StartsWith("피해를 8 줍니다."),
            "The hand shows the bonus on Strike and Strike+ and the base damage on Bash");

        Enemy enemy = battle.Enemies.First();
        int hp = enemy.Status.CurrentHp;
        Find<CardManager>().UseCard(basic, enemy);
        Expect(enemy.Status.CurrentHp == hp - 9, "Playing Strike deals the damage shown on the card");

        var multiHit = AssetDatabase.LoadAssetAtPath<CardData>("Assets/Datas/Rewards/ManyAttack.asset")
            .Base.Effects.OfType<DamageEffect>().Single();
        var practiceTarget = new EnemyStatus(30);
        const string multiStrikeName = "연속 타격";
        multiHit.Execute(new CardEffectContext(run.PlayerStatus, practiceTarget, cardName: multiStrikeName));
        Expect(practiceTarget.CurrentHp == 18
            && multiHit.GetDescription(run.PlayerStatus, null, multiStrikeName) == "피해를 6만큼 2번 줍니다.",
            "A named multi-hit attack receives the bonus per hit");

        adventure.BeginRun();
        Expect(!run.Relics.Contains(hammer) && strike.Base.GetDescription(run.PlayerStatus) == "피해를 6 줍니다.",
            "A new run clears the hammer bonus");
        Expect(run.TryAddRelic(hammer), "The fixture reenters the smith with the hammer already owned");
        Expect(run.TryEnterMapNode(approach.Id), "The route reaches the smith with the hammer");
        run.CompleteStage();
        Expect(adventure.SelectNode(eventNode.Id)
            && !Find<MapEventUI>().transform.Find("Choice" + choice).gameObject.activeSelf
            && !adventure.ChooseEvent(choice), "An owned relic disappears from the smith's options");
    }

    private static IEnumerator VerifyEliteRelicReward(RunManager run, AdventureController adventure, BattleManager battle, UIScreenFlowController flow)
    {
        adventure.BeginRun();
        int treasureRow = run.Map.Nodes.First(node => node.Type == MapNodeType.Treasure).Row;
        MapNode elite = run.Map.Nodes.First(node => node.Row > treasureRow && node.Type == MapNodeType.Elite);
        List<RelicData> pool = elite.Encounter.Rewards.RelicPool;
        foreach (RelicData relic in pool.Where(relic => relic.FirstTurnBlock > 0))
            Expect(run.TryAddRelic(relic), "The fixture leaves the horn and standard available");

        foreach (MapNode previous in run.Map.Nodes.Where(node => node.Row < elite.Row && node.Column == elite.Column))
        {
            if (previous.Type == MapNodeType.Treasure)
            {
                Expect(adventure.SelectNode(previous.Id) && adventure.ChooseEvent(0) && adventure.TryClaimTreasureRelic(),
                    "The route opens the shared chest before fighting the elite");
                adventure.ReturnFromEvent();
                continue;
            }
            Expect(run.TryEnterMapNode(previous.Id), "The route reaches the elite");
            run.CompleteStage();
        }

        RelicData chestRelic = run.Relics.Last();
        Expect(pool.Contains(chestRelic) && chestRelic.FirstTurnBlock == 0 && run.Gold == 25,
            "The chest awards an unowned elite relic and its fixed gold");
        RelicData remaining = pool.Single(relic => !run.Relics.Contains(relic));
        int gold = run.Gold;
        int relicCount = run.Relics.Count;
        int cards = run.MasterDeck.Cards.Count;
        Expect(adventure.SelectNode(elite.Id) && run.PlayerStatus.CurrentBlock == 10
            && run.PlayerStatus.AttackPower == chestRelic.FirstTurnStrength
            && run.PlayerStatus.CurrentEnergy == run.PlayerStatus.MaxEnergy + chestRelic.FirstTurnEnergy,
            "The relic from the chest applies in the elite encounter");
        foreach (Enemy enemy in battle.Enemies.ToArray()) enemy.Status.TakeDamage(int.MaxValue);
        while (!flow.IsResult) yield return null;
        BattleRewardOffer offer = battle.RewardOffer;
        Expect(battle.HasPendingCardReward && battle.HasPendingGoldReward && battle.HasPendingRelicReward
            && offer.Relic == remaining && run.Relics.Count == relicCount && run.Gold == gold,
            "Elite victory offers gold, an unowned relic and a card without granting them");
        var relicButton = Find<BattleRewardUI>().transform.Find("RewardSummary/RewardRelic").GetComponent<Button>();
        ExpectRelicIconAndTooltip(relicButton, Find<BattleRewardUI>().transform, remaining);

        relicButton.onClick.Invoke();
        relicButton.onClick.Invoke();
        battle.CheckBattleEnd();
        Expect(ReferenceEquals(offer, battle.RewardOffer) && run.Relics.Count == relicCount + 1
            && run.Relics.Contains(remaining) && !relicButton.gameObject.activeSelf && run.Gold == gold,
            "Clicking the relic pays it once without adding the unclaimed gold");
        NextButton().onClick.Invoke();
        var mapUI = Find<RunMapUI>();
        var reopen = mapUI.transform.Find("ReopenRewards")?.GetComponent<Button>();
        Expect(reopen != null && reopen.gameObject.activeInHierarchy && ReferenceEquals(offer, battle.RewardOffer)
            && battle.HasPendingGoldReward && battle.HasPendingCardReward && !battle.HasPendingRelicReward
            && run.Gold == gold && run.MasterDeck.Cards.Count == cards,
            "Opening the map keeps the original offer and its claim state");
        Expect(!adventure.SelectNode(-1) && reopen.gameObject.activeInHierarchy,
            "Rejecting a node keeps the reward return available");
        reopen.onClick.Invoke();
        var rewardSummary = relicButton.transform.parent;
        Expect(rewardSummary.gameObject.activeInHierarchy && !relicButton.gameObject.activeSelf
            && ReferenceEquals(offer, battle.RewardOffer),
            "Returning from the map reopens the same rewards without the claimed relic");
        rewardSummary.Find("OpenCardReward").GetComponent<Button>().onClick.Invoke();
        var rewardUI = new SerializedObject(Find<BattleRewardUI>());
        var card = (CardUI)rewardUI.FindProperty("rewardCards").GetArrayElementAtIndex(0).objectReferenceValue;
        card.GetComponent<Button>().onClick.Invoke();
        Expect(run.MasterDeck.Cards.Count == cards + 1 && battle.HasPendingGoldReward
            && !battle.HasPendingCardReward, "The original card reward can be claimed after returning");
        NextButton().onClick.Invoke();
        VerifyRelicBar(Find<RunMapUI>().transform, run);

        MapNode next = run.Map.Nodes.First(node => run.Map.CanEnter(node.Id));
        while (!next.IsCombat)
        {
            Expect(run.TryEnterMapNode(next.Id), "The route continues after elite victory");
            run.CompleteStage();
            next = run.Map.Nodes.First(node => run.Map.CanEnter(node.Id));
        }
        Expect(adventure.SelectNode(next.Id) && battle.RewardOffer == null && run.Gold == gold
            && run.PlayerStatus.CurrentEnergy == run.PlayerStatus.MaxEnergy + 1 && run.PlayerStatus.AttackPower == 1,
            "The chest and elite drops both apply in the next battle");
    }

    private static void VerifyMapHealth(RunMapUI map, PlayerStatus player)
    {
        if (Find<UIScreenFlowController>().HasCommonHUD)
        {
            RunHUD hud = Find<RunHUD>(); hud.Refresh();
            var data = new SerializedObject(hud);
            var label = (TMP_Text)data.FindProperty("healthText").objectReferenceValue;
            var image = (Image)data.FindProperty("healthFill").objectReferenceValue;
            Expect(hud.gameObject.activeInHierarchy && label.text == $"{player.CurrentHp} / {player.MaxHp}"
                && Mathf.Approximately(image.fillAmount, (float)player.CurrentHp / player.MaxHp),
                "shared HUD health remains visible and current on map");
            return;
        }
        var health = map.transform.Find("MapHealth") as RectTransform;
        Expect(health != null && health.gameObject.activeInHierarchy
            && health.anchorMin == Vector2.up && health.anchorMax == Vector2.up,
            "The map shows health in the upper-left HUD");
        var value = health.Find("Value").GetComponent<TMP_Text>();
        var fill = (RectTransform)health.Find("Track/Fill");
        Expect(value.text == $"{player.CurrentHp} / {player.MaxHp}"
            && Mathf.Approximately(fill.anchorMax.x, (float)player.CurrentHp / player.MaxHp),
            "The map health value and fill match the current player status");
    }

    private static void VerifyRelicBar(Transform screen, RunManager run)
    {
        if (Find<UIScreenFlowController>().HasCommonHUD)
        {
            RunHUD hud = Find<RunHUD>(); hud.Refresh();
            var data = new SerializedObject(hud);
            var tip = (RectTransform)data.FindProperty("tooltip").objectReferenceValue;
            var name = (TMP_Text)data.FindProperty("tooltipTitle").objectReferenceValue;
            var effect = (TMP_Text)data.FindProperty("tooltipDescription").objectReferenceValue;
            var items = hud.GetComponentsInChildren<RunRelicItem>();
            Expect(hud.gameObject.activeInHierarchy && items.Length == run.Relics.Count,
                "one shared HUD entry per owned relic");
            for (int i = 0; i < items.Length; i++)
            {
                items[i].OnPointerEnter(null);
                Expect(tip.gameObject.activeInHierarchy && name.text == run.Relics[i].DisplayName
                    && effect.text == run.Relics[i].GetEffectDescription(), "shared relic tooltip identifies effect");
                if (i > 0) { items[i - 1].OnPointerExit(null); Expect(tip.gameObject.activeSelf, "old relic exit keeps current tooltip"); }
            }
            if (items.Length > 0) items.Last().OnPointerExit(null);
            Expect(!tip.gameObject.activeSelf && !tip.GetComponent<Image>().raycastTarget, "shared tooltip closes and does not block input");
            return;
        }
        var bar = screen.Find("RelicBar") as RectTransform;
        Expect(bar != null && bar.gameObject.activeInHierarchy && bar.anchorMin == Vector2.up
            && bar.anchorMax == Vector2.up && bar.pivot == Vector2.up, "Relic bar is visible at the upper left");
        var targets = bar.GetComponentsInChildren<RelicTooltipTarget>();
        Expect(targets.Length == run.Relics.Count && !bar.GetComponent<Image>().raycastTarget,
            "There is one hover target per owned relic");
        Transform tooltip = bar.Find("RelicTooltip");
        var title = tooltip.Find("Title").GetComponent<TMP_Text>();
        var description = tooltip.Find("Description").GetComponent<TMP_Text>();
        Expect(!tooltip.gameObject.activeSelf && !tooltip.GetComponent<Image>().raycastTarget,
            "The tooltip starts hidden and does not intercept pointer input");
        for (int i = 0; i < targets.Length; i++)
        {
            var relic = run.Relics[i];
            var target = targets[i];
            target.OnPointerEnter(null);
            Expect(tooltip.gameObject.activeInHierarchy && title.text == relic.DisplayName
                && description.text == relic.GetEffectDescription(), "Hover identifies the relic and explains its effect");
            if (i > 0)
            {
                targets[i - 1].OnPointerExit(null);
                Expect(tooltip.gameObject.activeInHierarchy, "Leaving a previous relic does not hide the current tooltip");
            }
        }
        targets.Last().OnPointerExit(null);
        Expect(!tooltip.gameObject.activeSelf, "Leaving the current relic hides the tooltip");
    }

    private static void ExpectRelicIconAndTooltip(Button button, Transform screen, RelicData relic)
    {
        var icon = button.transform.Find("Icon").GetComponent<Image>();
        Expect(button.gameObject.activeInHierarchy && icon.sprite == relic.Icon && icon.sprite != null,
            "The offered relic uses its icon");
        var target = button.GetComponent<RelicTooltipTarget>();
        target.OnPointerEnter(null);
        Transform tooltip = screen.Find("RelicOfferTooltip");
        Expect(tooltip.gameObject.activeInHierarchy
            && tooltip.Find("Title").GetComponent<TMP_Text>().text == relic.DisplayName
            && tooltip.Find("Description").GetComponent<TMP_Text>().text == relic.GetEffectDescription(),
            "Hover shows the relic name and full effect");
        target.OnPointerExit(null);
    }

    private static TMP_Text MapGoldText()
    {
        if (!Find<UIScreenFlowController>().HasCommonHUD)
            return Find<RunMapUI>().transform.Find("MapGold").GetComponent<TMP_Text>();
        RunHUD hud = Find<RunHUD>(); hud.Refresh();
        return (TMP_Text)new SerializedObject(hud).FindProperty("goldText").objectReferenceValue;
    }

    private static void VerifyShopNode(RunManager run, AdventureController adventure, UIScreenFlowController flow)
    {
        MapNode node = run.Map.Nodes.Single(n => n.Type == MapNodeType.Shop);
        Button button = NodeButton(node.Id);
        MapNodeIcon icon = button.GetComponentInChildren<MapNodeIcon>();
        Expect(icon.Kind == MapNodeType.Shop && !icon.Unknown && !button.interactable,
            "shop icon is visible and the distant shop is locked");
        foreach (MapNode previous in run.Map.Nodes.Where(n => n.Row < node.Row && n.Column == node.Column))
        {
            Expect(run.TryEnterMapNode(previous.Id), "same-column route leads to shop");
            run.CompleteStage();
        }
        Expect(button.interactable, "adjacent shop becomes selectable");
        foreach (RelicData owned in node.Shop.RelicPool.Where(relic => relic.FirstTurnBlock > 0))
            Expect(run.TryAddRelic(owned), "The run already owns two shop relics");
        button.onClick.Invoke();
        ShopUI shop = Find<ShopUI>();
        Expect(flow.IsEvent && adventure.IsShopping && adventure.CurrentEvent == null
            && shop.gameObject.activeInHierarchy && shop.OfferViews.Count == 5,
            "shop button immediately opens card offers");
        var inventory = adventure.CurrentShop;
        Transform relicRow = shop.transform.Find("ShopOffers/RelicOffers");
        Expect(inventory.Relics.Count == ShopInventory.RelicCount && inventory.Relics.All(relic => !run.OwnsRelic(relic))
            && relicRow.GetComponentsInChildren<Button>().Length == ShopInventory.RelicCount,
            "The shop shows three unowned relics");
        int relicIndex = Array.FindIndex(inventory.Relics.ToArray(), relic => relic.FirstTurnEnergy > 0);
        Button relicButton = relicRow.Find("RelicOffer" + relicIndex).GetComponent<Button>();
        RelicData relicReward = inventory.GetRelic(relicIndex);
        ExpectRelicIconAndTooltip(relicButton, shop.transform, relicReward);
        Expect(!relicButton.interactable, "The relic remains readable with insufficient gold");
        relicButton.onClick.Invoke();
        Expect(run.Gold == 0 && !run.OwnsRelic(relicReward), "An unaffordable relic cannot be purchased");
        run.AddGold(250);
        flow.ShowPauseScreen(); flow.ResumeGame();
        Expect(ReferenceEquals(adventure.CurrentShop, inventory) && shop.gameObject.activeInHierarchy,
            "pause and resume preserve shop inventory");
        int cards = run.MasterDeck.Cards.Count;
        Button discountedCard = shop.OfferViews[inventory.DiscountIndex].GetComponent<Button>();
        discountedCard.onClick.Invoke();
        discountedCard.onClick.Invoke();
        Expect(run.Gold == 225 && run.MasterDeck.Cards.Count == cards + 1
            && inventory.IsSold(inventory.DiscountIndex), "discounted shop purchase updates gold, deck and stock");
        Button remove = shop.transform.Find("ShopOffers/RemoveCard").GetComponent<Button>();
        remove.onClick.Invoke();
        shop.RemovalViews[0].GetComponent<Button>().onClick.Invoke();
        shop.ConfirmButton.onClick.Invoke();
        Expect(inventory.CardRemovalUsed && !remove.interactable && run.Gold == 175
            && run.MasterDeck.Cards.Count == cards && run.CardRemovalPrice == 100,
            "successful removal closes the picker and disables the service");
        Expect(!adventure.RemoveShopCard(run.MasterDeck.Cards[0]) && run.Gold == 175
            && run.MasterDeck.Cards.Count == cards && run.CardRemovalPrice == 100,
            "second removal is rejected even when the player can afford it");

        int goldBeforeRelic = run.Gold;
        int relicsBefore = run.Relics.Count;
        relicButton.onClick.Invoke();
        relicButton.onClick.Invoke();
        Expect(run.Gold == goldBeforeRelic - inventory.RelicPrice && run.Relics.Count == relicsBefore + 1
            && run.OwnsRelic(relicReward) && !adventure.BuyShopRelic(relicIndex)
            && !relicButton.interactable && relicButton.GetComponentInChildren<TMP_Text>().text == "품절",
            "Purchasing awards the relic once and removes it from the shop display");
        var sharedRewards = run.Map.Nodes.First(n => n.Type == MapNodeType.Treasure).Event.TreasureRelicRewards;
        RelicData nextDrop = sharedRewards.CreateOffer(new System.Random(0), run.Relics).Relic;
        Expect(nextDrop != null && !run.OwnsRelic(nextDrop), "Chest and elite drops skip the purchased relic");

        shop.transform.Find("ShopOffers/LeaveShop").GetComponent<Button>().onClick.Invoke();
        Expect(flow.IsMap && node.Completed && run.Map.ActiveNode == null && !adventure.SelectNode(node.Id),
            "leaving closes the shop and completes its node once");
        VerifyRelicBar(Find<RunMapUI>().transform, run);
    }
    private static Button NodeButton(int id) => UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Single(b => b.name == "MapNode_" + id);
    private static Button NextButton() => (Button)new SerializedObject(Find<PlayHUD>())
        .FindProperty("nextBattleButton").objectReferenceValue;
    private static void ClaimCard()
    {
        BattleRewardUI ui = Find<BattleRewardUI>();
        var rewardUI = new SerializedObject(ui);
        var choices = (GameObject)rewardUI.FindProperty("choicesRoot").objectReferenceValue;
        Transform summary = ui.transform.Find("RewardSummary");
        Button open = summary.Find("OpenCardReward").GetComponent<Button>();
        var gold = summary.Find("GoldRow").GetComponent<Button>();
        if (gold.gameObject.activeSelf) gold.onClick.Invoke();
        var relic = summary.Find("RewardRelic").GetComponent<Button>();
        if (relic.gameObject.activeSelf) relic.onClick.Invoke();
        Expect(summary.gameObject.activeInHierarchy && !choices.activeSelf,
            "A new victory opens the reward list with its cards folded");
        open.onClick.Invoke();
        Expect(choices.activeInHierarchy && !summary.gameObject.activeSelf, "The reward button opens the card choices");
        var card = (CardUI)rewardUI.FindProperty("rewardCards").GetArrayElementAtIndex(0).objectReferenceValue;
        card.GetComponent<Button>().onClick.Invoke();
        Expect(summary.gameObject.activeInHierarchy && !choices.activeSelf && !open.gameObject.activeSelf,
            "Claiming a card returns to the reward list");
        Expect(!Find<BattleManager>().HasPendingCardReward, "actual reward card click completes selection");
    }
    private static void Capture(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        typeof(BattleValidation).GetMethod("CapturePreview", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { name });
    }
}
