using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerStartPos : MonoBehaviour
{
    [SerializeField] private GameObject PlayerPos;
    [SerializeField] private GameObject[] SpawnPositions;

    private void Awake() 
    {
        if (SpawnPositions == null) return;
        var choices = System.Array.FindAll(SpawnPositions, point => point != null);
        if (choices.Length == 0) return;
        int rand = Random.Range(0, choices.Length);
        choices[rand].SetActive(true);
        if (PlayerPos != null)
            PlayerPos.transform.position = choices[rand].transform.position;
    }
}
