using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BountyRow : MonoBehaviour
{
    [SerializeField] Image icon;
    [SerializeField] TMP_Text speciesName;
    [SerializeField] TMP_Text price;
    [SerializeField, Tooltip("Off: the letter shows just the item icon and the amount.")]
    bool showName;
    [SerializeField, Tooltip("Price color when Higher Bounties doubled this species today.")]
    Color doubledColor = new(1f, 0.83f, 0.3f);
    Color normalColor;
    bool colorSaved;

    public void Bind(CreatureData species)
    {
        icon.sprite = species.itemIcon;
        icon.enabled = icon.sprite != null;
        speciesName.gameObject.SetActive(showName);
        speciesName.text = species.displayName;
        if (!colorSaved) { normalColor = price.color; colorSaved = true; }
        bool doubled = Upgrades.IsBountyDoubled(species);
        price.text = $"${Upgrades.BountyFor(species)}";
        price.color = doubled ? doubledColor : normalColor;
    }
}
