using UnityEngine;
using UnityEngine.InputSystem;

public class GateButton : MonoBehaviour
{
    public Animator gateAnimator;
    public AudioSource gateSound;

    private bool playerNearby;

    private void Update()
    {
        if (Keyboard.current != null &&
            Keyboard.current.eKey.wasPressedThisFrame)
        {
            Debug.Log("Unity received E");

            if (playerNearby)
            {
                Debug.Log("E pressed: opening gate");
                gateAnimator.SetTrigger("Raise");

                if (gateSound != null)
                   gateSound.Play();
            }
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerNearby = true;
        }
    }   

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerNearby = false;
        }
    }
}