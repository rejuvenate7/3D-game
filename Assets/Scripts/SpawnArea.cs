using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class SpawnArea : MonoBehaviour
{
    private BoxCollider box;
    private void Awake() { box = GetComponent<BoxCollider>(); if (box != null) box.isTrigger = true; }
    private void Reset()
    {
        box = GetComponent<BoxCollider>();
        if (box == null) return;
        box.isTrigger = true; box.size = new Vector3(8f, 5f, 8f); box.center = Vector3.up;
    }
    private void OnValidate() { var b = GetComponent<BoxCollider>(); if (b != null) b.isTrigger = true; }
    public bool Contains(PlayerMovement player)
    {
        if (box == null) box = GetComponent<BoxCollider>();
        return isActiveAndEnabled && player != null && RunTriggerUtility.ContainsRoot(box, player.transform);
    }
}
