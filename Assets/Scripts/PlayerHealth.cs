using UnityEngine;

[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    [Min(1f)] public float totalHealth = 100f;
    [Min(0f)] public float currentHealth;
    [Tooltip("Health lost for one water death, not damage every frame spent touching water.")]
    [Min(0f)] public float waterDeathDamage = 25f;
    public bool IsDead => currentHealth <= 0f;
    public float Fraction => Mathf.Clamp01(currentHealth / Mathf.Max(1f, totalHealth));
    private void Awake() { RestoreFullHealth(); }
    public void RestoreFullHealth() { currentHealth = Mathf.Max(1f, totalHealth); }
    public bool TakeDamage(float amount)
    {
        currentHealth = Mathf.Clamp(currentHealth - Mathf.Max(0f, amount), 0f, Mathf.Max(1f, totalHealth));
        return IsDead;
    }
    private void OnValidate()
    {
        totalHealth = Mathf.Max(1f, totalHealth);
        waterDeathDamage = Mathf.Max(0f, waterDeathDamage);
        currentHealth = Mathf.Clamp(currentHealth, 0f, totalHealth);
    }
}
