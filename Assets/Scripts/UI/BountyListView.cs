using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class BountyListView : MonoBehaviour
{
    [SerializeField] ForestRoster roster;
    [SerializeField] BountyRow rowPrefab;
    [SerializeField] ScrollRect scroll;

    readonly List<BountyRow> rows = new();
    bool showingGoat;

    void OnEnable() => Refresh();

    void Update()
    {
        if (showingGoat != roster.GoatOnly) Refresh();
    }

    void Refresh()
    {
        showingGoat = roster.GoatOnly;
        var listed = new HashSet<CreatureData>();
        var today = roster.Today(GameManager.I ? GameManager.I.ForestSeed : 12345);   // only today's species
        int count = 0;
        if (showingGoat && roster.StoryGoat) BindRow(roster.StoryGoat, ref count);
        else
        foreach (var entry in roster.Entries)
        {
            if (!entry.IsEligible || !today.Contains(entry.creature) || !listed.Add(entry.creature)) continue;
            BindRow(entry.creature, ref count);
        }
        for (int i = count; i < rows.Count; i++)
            rows[i].gameObject.SetActive(false);

        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
    }

    void BindRow(CreatureData species, ref int count)
    {
        if (count == rows.Count) rows.Add(Instantiate(rowPrefab, scroll.content));
        var row = rows[count++];
        row.Bind(species);
        row.gameObject.SetActive(true);
    }
}
