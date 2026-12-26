using UnityEngine;

public class Medical : MonoBehaviour
{
    public GameObject player;
    public PlayerAttributes playerAttributes;
    public float med = 50f;

    void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || !PlayerAttributes.IsPlayerBody(other, ref playerAttributes)) return;
        if (playerAttributes.hp >= playerAttributes.maxHp) return;

        gameObject.SetActive(false);
        playerAttributes.AddHp(med);
    }
}
