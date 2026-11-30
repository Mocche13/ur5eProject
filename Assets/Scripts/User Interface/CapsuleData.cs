using UnityEngine;

[CreateAssetMenu(fileName = "NewCapsuleData", menuName = "Catalog/Capsule Data")]
public class CapsuleData : ScriptableObject
{
    [Header("Identificazione UI & Visione")]
    public string capsuleName;
    [Tooltip("Nome esatto della classe nel modello YOLO: AMM_PP, BLUE_Comp, DG_Paper, DG_PP, DIVA_PP, N_Alu, N_PLA")]
    public string yoloClassName;
    public GameObject prefab3D;

    [Header("Audio Vocale (Inglese)")]
    [Tooltip("Clip audio che dice 'You selected capsule X'")]
    public AudioClip selectionVoiceClip;

    [Header("Specifiche Tecniche")]
    public string originalManufacturer;
    public string compatibleManufacturer;
    public string material;
    public string compatibleMachines;
    public string productType;
}