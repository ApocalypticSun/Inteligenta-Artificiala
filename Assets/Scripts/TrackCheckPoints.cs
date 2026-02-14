using System;
using System.Collections.Generic;
using UnityEngine;

public class TrackCheckPoints : MonoBehaviour
{
    public event EventHandler<CarCheckpointEventArgs> OnCarCorrectCheckpoint;
    public event EventHandler<CarCheckpointEventArgs> OnCarWrongCheckpoint;

    private List<CheckpointSingle> checkpointSingleList;
    private int nextCheckpointSingleIndex;
    
    private void Awake()
    {
        Transform checkpointsTransform = transform.Find("Checkpoints");
        
        checkpointSingleList = new List<CheckpointSingle>();
        foreach(Transform checkpointTransform in checkpointsTransform)
        {
            CheckpointSingle checkpointSingle = checkpointTransform.GetComponent<CheckpointSingle>();
            checkpointSingle.SetTrackCheckpoints(this);
            checkpointSingleList.Add(checkpointSingle);
        }
        nextCheckpointSingleIndex = 0;
    }

    public void PlayerThroughCheckpoint(CheckpointSingle checkpointSingle, Transform carTransform)
{
    int checkpointIndex = checkpointSingleList.IndexOf(checkpointSingle);
    Debug.Log($"Checkpoint {checkpointIndex} hit. Expected: {nextCheckpointSingleIndex}");

    // Special case: First checkpoint after completing full lap
    if (checkpointIndex == 0 && nextCheckpointSingleIndex >= checkpointSingleList.Count)
    {
        nextCheckpointSingleIndex = 1; // Start new lap at checkpoint 1
        OnCarCorrectCheckpoint?.Invoke(this, new CarCheckpointEventArgs { carTransform = carTransform });
        Debug.Log("Lap transition - starting new lap");
        return;
    }

    // Normal checkpoint progression
    if (checkpointIndex == nextCheckpointSingleIndex)
    {
        nextCheckpointSingleIndex = (checkpointIndex + 1) % checkpointSingleList.Count;
        OnCarCorrectCheckpoint?.Invoke(this, new CarCheckpointEventArgs { carTransform = carTransform });
    }
    else
    {
        OnCarWrongCheckpoint?.Invoke(this, new CarCheckpointEventArgs { carTransform = carTransform });
    }
}

    public class CarCheckpointEventArgs : EventArgs
    {
        public Transform carTransform { get; set; }
    }

    public void ResetCheckpoint(Transform carTransform)
    {
        nextCheckpointSingleIndex = 0;
        Debug.Log("Checkpoints reset to index 0");
    }

    public Transform GetNextCheckpoint(Transform carTransform)
    {
        if (checkpointSingleList.Count == 0) return null;
        return checkpointSingleList[nextCheckpointSingleIndex].transform;
    }

    public int GetCheckpointCount()
    {
        return checkpointSingleList.Count;
    }
}