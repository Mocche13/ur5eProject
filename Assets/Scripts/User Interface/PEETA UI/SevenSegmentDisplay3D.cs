using UnityEngine;
using TMPro;

public class SevenSegmentDisplay3D : MonoBehaviour
{
    [Header("Sorgente Testo Quantità")]
    public TMP_Text sourceQuantityText;

    [Header("Materiali LED 7-Segmenti")]
    public Material matSegmentOn;
    public Material matSegmentOff;

    private Renderer[,] digitRenderers = new Renderer[4, 7];
    private string lastRendered = null;

    // Mappa standard a 7 segmenti: A, B, C, D, E, F, G
    private static readonly int[,] DigitMasks = new int[10, 7]
    {
        {1,1,1,1,1,1,0}, // 0
        {0,1,1,0,0,0,0}, // 1
        {1,1,0,1,1,0,1}, // 2
        {1,1,1,1,0,0,1}, // 3
        {0,1,1,0,0,1,1}, // 4
        {1,0,1,1,0,1,1}, // 5
        {1,0,1,1,1,1,1}, // 6
        {1,1,1,0,0,0,0}, // 7
        {1,1,1,1,1,1,1}, // 8
        {1,1,1,1,0,1,1}  // 9
    };

    // Pattern speciali per codici/messaggi (es. "-" o "E")
    private static readonly int[] DashMask = { 0, 0, 0, 0, 0, 0, 1 };

    void Awake()
    {
        string[] segNames = { "Seg_A", "Seg_B", "Seg_C", "Seg_D", "Seg_E", "Seg_F", "Seg_G" };
        for (int d = 0; d < 4; d++)
        {
            for (int s = 0; s < 7; s++)
            {
                Transform t = FindDeepChild(transform, $"Display_Digit_{d}_{segNames[s]}");
                if (t != null)
                    digitRenderers[d, s] = t.GetComponent<Renderer>();
            }
        }
    }

    void Update()
    {
        if (sourceQuantityText == null || matSegmentOn == null || matSegmentOff == null) return;

        string current = sourceQuantityText.text.Trim();
        if (current == lastRendered) return;
        lastRendered = current;

        string padded = current.PadLeft(4, ' ');
        if (padded.Length > 4)
            padded = padded.Substring(padded.Length - 4);

        for (int d = 0; d < 4; d++)
        {
            char c = padded[d];
            bool isDigit = char.IsDigit(c);
            bool isDash = (c == '-' || c == '_');
            int val = isDigit ? (c - '0') : 0;

            for (int s = 0; s < 7; s++)
            {
                if (digitRenderers[d, s] == null) continue;

                bool isOn = false;
                if (isDigit) isOn = DigitMasks[val, s] == 1;
                else if (isDash) isOn = DashMask[s] == 1;

                digitRenderers[d, s].sharedMaterial = isOn ? matSegmentOn : matSegmentOff;
            }
        }
    }

    private Transform FindDeepChild(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
            Transform found = FindDeepChild(child, childName);
            if (found != null) return found;
        }
        return null;
    }
}