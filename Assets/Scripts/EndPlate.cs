using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class EndPlate : MonoBehaviour
{
    public static readonly List<EndPlate> Active = new List<EndPlate>();
    private BoxCollider box;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearRegistry() { Active.Clear(); }
    private void OnEnable()
    {
        box = GetComponent<BoxCollider>();
        if (box != null) box.isTrigger = true;
        if (!Active.Contains(this)) Active.Add(this);
    }
    private void OnDisable() { Active.Remove(this); }
    private void Reset()
    {
        var b = GetComponent<BoxCollider>();
        if (b == null) return;
        b.isTrigger = true; b.size = new Vector3(3f, 2f, 3f); b.center = Vector3.up;
    }
    private void OnValidate() { var b = GetComponent<BoxCollider>(); if (b != null) b.isTrigger = true; }
    public bool Touches(CharacterController player, Vector3 previousCenter) => RunTriggerUtility.Touches(box, player, previousCenter);
}
