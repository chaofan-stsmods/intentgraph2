using Godot;
using HarmonyLib;
using IntentGraph2.Models;
using IntentGraph2.Patches;
using IntentGraph2.Utils;
using IntentGraph2.Utils.GraphGenerator;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using System;
using System.Collections.Generic;
using System.Linq;

namespace IntentGraph2.Scenes;

public partial class NIntentGraphBestiary : Control
{
    private MonsterModel? monster;
    private EncounterModel? encounter;
    private RoomType encounterType = RoomType.Monster;
    private List<Graph> graphs = new List<Graph>();
    private int currentGraphIndex = 0;

    private NIntentGraph? intentGraph;
    private NIgArrowButton? previousGraph;
    private NIgArrowButton? nextGraph;
    private NIgTickbox? dreadCheck;
    private bool ascension9 = false;
    private bool dread = false;

    public MonsterModel? Monster
    {
        get => monster;
        set
        {
            if (monster == value)
            {
                return;
            }
            monster = value;
            if (value != null)
            {
                encounter = null;
                GenerateGraphs();
            }
            else
            {
                ClearGraphs();
            }
        }
    }

    public EncounterModel? Encounter
    {
        get => encounter;
        set
        {
            if (encounter == value)
            {
                return;
            }
            encounter = value;
            if (encounter != null)
            {
                monster = null;
                GenerateGraphs();
            }
            else
            {
                ClearGraphs();
            }
        }
    }

    public RoomType EncounterType
    {
        get => encounterType;
        set
        {
            this.encounterType = value;
#if !LESS_THAN_0_113_0
            if (dreadCheck != null)
            {
                dreadCheck.Visible = encounterType == RoomType.Boss;
                if (!dreadCheck.Visible)
                {
                    dreadCheck.IsTicked = false;
                }
            }
#endif
        }
    }

    public override void _Ready()
    {
        intentGraph = GetNode<NIntentGraph>("%IntentGraph");
        previousGraph = GetNode<NIgArrowButton>("%PreviousGraph");
        nextGraph = GetNode<NIgArrowButton>("%NextGraph");
        var ascension9Check = GetNode<NIgTickbox>("%Ascension9");
        dreadCheck = GetNode<NIgTickbox>("%Dread");
        var showIntentGraphCheck = GetNode<NIgTickbox>("%ShowIntentGraph");
        var description = GetParent()?.GetNodeOrNull<Control>("%Description");

        intentGraph.AnimatedIcons = IntentGraphMod.Config.UseAnimatedIntentIcon;

        previousGraph.Released += (evt) =>
        {
            if (graphs.Count > 0)
            {
                currentGraphIndex = (currentGraphIndex - 1 + graphs.Count) % graphs.Count;
                SetGraph(graphs[currentGraphIndex]);
            }
        };

        nextGraph.Released += (evt) =>
        {
            if (graphs.Count > 0)
            {
                currentGraphIndex = (currentGraphIndex + 1) % graphs.Count;
                SetGraph(graphs[currentGraphIndex]);
            }
        };

        ascension9Check.IsTicked = false;
        ascension9Check.Toggled += (tickbox) =>
        {
            ascension9 = tickbox.IsTicked;
            if (!ascension9)
            {
                dreadCheck.IsTicked = false;
                dread = false;
            }
            if (monster != null || encounter != null)
            {
                GenerateGraphs();
            }
        };

        var ascension9Label = ascension9Check.Label;
        var ascensionLevelText = LocString.GetIfExists("ascension", "LEVEL_09.title");
        if (ascensionLevelText != null && ascension9Label != null)
        {
            ascension9Label.Text = ascensionLevelText.GetFormattedText();
        }

        dreadCheck.Toggled += (tickbox) =>
        {
            dread = tickbox.IsTicked;
            if (dread)
            {
                ascension9Check.IsTicked = true;
                ascension9 = true;
            }
            if (monster != null || encounter != null)
            {
                GenerateGraphs();
            }
        };

        var dreadLabel = dreadCheck.Label;
        var dreadText = LocString.GetIfExists("main_menu_ui", "DREAD.title");
        if (dreadText != null && dreadLabel != null)
        {
            dreadLabel.Text = dreadText.GetFormattedText();
        }

        showIntentGraphCheck.IsTicked = true;
        if (description != null)
        {
            showIntentGraphCheck.IsTicked = false;
            intentGraph.Visible = false;
            ascension9Check.Visible = false;
            previousGraph.Visible = false;
            nextGraph.Visible = false;
        }

        showIntentGraphCheck.Toggled += (tickbox) =>
        {
            intentGraph.Visible = tickbox.IsTicked;
            ascension9Check.Visible = tickbox.IsTicked;

#if !LESS_THAN_0_113_0
            dreadCheck.Visible = encounterType == RoomType.Boss;
            if (!dreadCheck.Visible)
            {
                dreadCheck.IsTicked = false;
            }
#endif

            previousGraph.Visible = tickbox.IsTicked && graphs.Count > 1;
            nextGraph.Visible = tickbox.IsTicked && graphs.Count > 1;
            if (description != null)
            {
                description.Visible = !tickbox.IsTicked;
            }
        };

        var intentGraphText = LocString.GetIfExists("settings_ui", "INTENTGRAPH2.mod_title");
        if (intentGraphText != null && showIntentGraphCheck.Label != null)
        {
            showIntentGraphCheck.Label.Text = intentGraphText.GetFormattedText();
        }

        GenerateGraphs();
    }

    public override void _Input(InputEvent evt)
    {
        if (intentGraph != null && evt is InputEventKey evtKey && evtKey.IsPressed() && IntentGraphMod.Config.ToggleIntentGraphKey == evtKey.Keycode)
        {
            Visible = !Visible;
            GetViewport().SetInputAsHandled();
        }
    }

    public void GenerateGraphs()
    {
        if (monster == null && encounter == null)
        {
            ClearGraphs();
            return;
        }

        HasAscensionLevelPatches.OverwriteAsensionLevel = ascension9 ? AscensionLevel.DeadlyEnemies : AscensionLevel.None;
        IsDreadPatches.OverwriteIsDread = dread;
        try
        {
            graphs.Clear();

            var addedGraphs = new HashSet<Graph>();
            var encounters = encounter != null ? [encounter] :
                ModelDb.AllEncounters.Where(e => e.AllPossibleMonsters.Any(m => monster == null || m.Id == monster.Id)).ToList();

            foreach (var canonicalEncounter in encounters)
            {
                var encounter = canonicalEncounter.ToMutable();
                new Traverse(encounter).Field("_rng").SetValue(NewRng());
                encounter.GenerateMonstersWithSlots(NullRunState.Instance);

                foreach (var (monsterModel, slot) in encounter.MonstersWithSlots.Where(t => monster == null || t.Item1.Id == monster.Id))
                {
                    var graph = IntentGraphGenerator.GenerateGraphForBestiary(monsterModel, encounter, slot);
                    if (graph != null)
                    {
                        addedGraphs.Add(graph);
                    }
                }

                // Consider all possible monsters in case summoning
                foreach (var canonicalMonsterModel in canonicalEncounter.AllPossibleMonsters.Where(m => monster == null || m.Id == monster.Id))
                {
                    var slots = canonicalEncounter.Slots;
                    if (slots.Count == 0)
                    {
                        slots = new List<string> { "" };
                    }

                    foreach (var slot in slots)
                    {
                        var monsterModel = canonicalMonsterModel.ToMutable();
                        var graph = IntentGraphGenerator.GenerateGraphForBestiary(monsterModel, encounter, slot);
                        if (graph != null)
                        {
                            addedGraphs.Add(graph);
                        }
                    }
                }
            }

            graphs.AddRange(addedGraphs);

            currentGraphIndex = Math.Max(0, Math.Min(currentGraphIndex, graphs.Count - 1));
            if (intentGraph != null)
            {
                SetGraph(graphs.Count > 0 ? graphs[currentGraphIndex] : null);
            }

            if (previousGraph != null && nextGraph != null)
            {
                previousGraph.Visible = graphs.Count > 1;
                nextGraph.Visible = graphs.Count > 1;
            }
        }
        catch (Exception ex)
        {
            IgLogger.Error($"Error generating graphs for {(monster != null ? monster.Title.GetFormattedText() : encounter != null ? encounter.Title.GetFormattedText() : null)}: {ex}");
            ClearGraphs();
        }
        finally
        {
            HasAscensionLevelPatches.OverwriteAsensionLevel = null;
            IsDreadPatches.OverwriteIsDread = null;
        }
    }

    private void ClearGraphs()
    {
        graphs.Clear();
        currentGraphIndex = 0;
        if (intentGraph != null)
        {
            intentGraph.Graph = null;
        }
        if (previousGraph != null && nextGraph != null)
        {
            previousGraph.Visible = false;
            nextGraph.Visible = false;
        }
    }

    private void SetGraph(Graph? graph)
    {
        if (intentGraph == null)
        {
            return;
        }

        intentGraph.Graph = graph;

        if (graph == null)
        {
            return;
        }

        var scale = graph.Height < 3 ? 1 : Math.Max(0.8f, 3 / graph.Height);
        intentGraph.GraphScale = new Vector2(scale, scale);
    }

    private Rng NewRng()
    {
        var rngType = typeof(Rng);
        var constructor = rngType.GetConstructor([typeof(ulong)]);
        if (constructor != null)
        {
            return (Rng)constructor.Invoke([(ulong)0]);
        }

        constructor = rngType.GetConstructor([typeof(uint), typeof(int)]);
        if (constructor != null)
        {
            return (Rng)constructor.Invoke([(uint)0, 0]);
        }

        throw new Exception("No suitable constructor found for Rng.");
    }
}
