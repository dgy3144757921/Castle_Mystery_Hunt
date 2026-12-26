using UnityEngine;

public class Coin : MonoBehaviour
{
    public GameObject player;
    public PlayerAttributes playerAttributes;
    public int coinValue = 100;

    void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || !PlayerAttributes.IsPlayerBody(other, ref playerAttributes)) return;

        gameObject.SetActive(false);
        playerAttributes.AddCoin(coinValue);
    }
}
