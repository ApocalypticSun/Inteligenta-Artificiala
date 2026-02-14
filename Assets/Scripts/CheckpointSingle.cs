using UnityEngine;

public class CheckpointSingle : MonoBehaviour
{
    private TrackCheckPoints trackCheckPoints;
    
    private void OnTriggerEnter(Collider other)
    {
        // Only trigger for objects with CarDriver component
        if(other.TryGetComponent<CarDriver>(out _))
        {
            trackCheckPoints.PlayerThroughCheckpoint(this, other.transform);
        }
    }
    
    public void SetTrackCheckpoints(TrackCheckPoints trackCheckPoints)
    {
        this.trackCheckPoints = trackCheckPoints;
    }
}