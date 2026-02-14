using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

public class CarDriverAgent : Agent
{
    [Header("References")]
    [SerializeField] private TrackCheckPoints trackCheckPoints;
    [SerializeField] private Transform spawnPosition;
    [SerializeField] private CarDriver carDriver;

    [Header("Movement Incentives")]
    [SerializeField] private float baseCheckpointReward = 2f;
    [SerializeField] private float forwardMovementBonus = 0.005f;
    [SerializeField] private float speedBonusMultiplier = 0.08f;
    [SerializeField] private float turnAlignmentBonus = 0.04f;
    [SerializeField] private float turnProgressBonus = 0.02f;
    [SerializeField] private float lapCompleteReward = 8f;

    [Header("Wall Safety")]
    [SerializeField] private float wallHitPenalty = -8f;
    [SerializeField] private float wallStayPenalty = -0.5f;
    [SerializeField] private float minSafeDistance = 1.5f;
    [SerializeField] private float wallProximityPenalty = -0.5f;

    [Header("Training Stability")]
    [SerializeField] private float wrongCheckpointPenalty = -4f;
    [SerializeField] private float timePenalty = -0.0005f;
    [SerializeField] private float maxEpisodeDuration = 90f;
    [SerializeField] private float minSpeedThreshold = 0.25f;
    [SerializeField] private float loopingPenalty = -0.2f;

    private Rigidbody rb;
    private Vector3 lastPosition;
    private float timeSinceLastCheckpoint;
    private float timeSinceLastNegativeReward;
    private float recentWallPenaltyAccum;
    private float episodeStartTime;
    private int checkpointCount;
    private int lapCount;
    private const float rayLength = 30f;

    private void Awake()
    {
        carDriver = GetComponent<CarDriver>();
        rb = GetComponent<Rigidbody>();
    }

    private void Start()
    {
        trackCheckPoints.OnCarCorrectCheckpoint += TrackCheckPoints_OnCarCorrectCheckpoint;
        trackCheckPoints.OnCarWrongCheckpoint += TrackCheckPoints_OnCarWrongCheckpoint;
    }

    public override void OnEpisodeBegin()
    {
        transform.position = spawnPosition.position + new Vector3(Random.Range(-1f, +1f), 0, Random.Range(-1f, +1f));
        transform.forward = Quaternion.Euler(0f, Random.Range(-10f, 10f), 0f) * spawnPosition.forward;

        trackCheckPoints.ResetCheckpoint(transform);
        carDriver.StopCompletely();

        lastPosition = transform.position;
        timeSinceLastCheckpoint = 0f;
        timeSinceLastNegativeReward = 0f;
        recentWallPenaltyAccum = 0f;
        episodeStartTime = Time.time;
        checkpointCount = 0;
        lapCount = 0;
    }

    private float GetDynamicCheckpointReward()
    {
        float speedBonus = carDriver.GetNormalizedSpeed() * 0.7f;
        float progressBonus = (float)checkpointCount / trackCheckPoints.GetCheckpointCount();
        float wallBonus = Mathf.Max(0f, 1f - recentWallPenaltyAccum);
        return baseCheckpointReward + speedBonus + progressBonus + wallBonus;
    }

    private void Update()
    {
        // Anti-looping logic
        if (carDriver.GetNormalizedSpeed() < minSpeedThreshold && Mathf.Abs(carDriver.GetTurnInput()) > 0.8f)
        {
            AddReward(loopingPenalty * Time.deltaTime);
        }

        // Soft positive reward if agent hasn't made a mistake recently
        timeSinceLastNegativeReward += Time.deltaTime;
        if (timeSinceLastNegativeReward > 5f)
        {
            AddReward(0.01f);
            timeSinceLastNegativeReward = 0f;
        }

        // Max episode duration
        if (Time.time - episodeStartTime > maxEpisodeDuration)
        {
            EndEpisode();
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Transform nextCheckpoint = trackCheckPoints.GetNextCheckpoint(transform);
        if (nextCheckpoint != null)
        {
            Vector3 directionToCheckpoint = (nextCheckpoint.position - transform.position).normalized;
            sensor.AddObservation(directionToCheckpoint);
            sensor.AddObservation(Vector3.Dot(transform.forward, directionToCheckpoint));
            sensor.AddObservation(Vector3.SignedAngle(transform.forward, directionToCheckpoint, Vector3.up) / 180f);
            sensor.AddObservation(Vector3.Distance(transform.position, nextCheckpoint.position) / 100f);
        }
        else
        {
            sensor.AddObservation(Vector3.zero);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        sensor.AddObservation(carDriver.GetNormalizedSpeed());
        sensor.AddObservation(carDriver.GetTurnInput());
        sensor.AddObservation(rb.velocity.normalized);
        sensor.AddObservation(rb.angularVelocity.y / 5f);

        ProcessWallObservations(sensor);
    }

    private void ProcessWallObservations(VectorSensor sensor)
    {
        float closestWallDistance = float.MaxValue;
        var rayOutput = RayPerceptionSensor.Perceive(GetComponent<RayPerceptionSensorComponent3D>().GetRayPerceptionInput());

        foreach (var ray in rayOutput.RayOutputs)
        {
            if (ray.HasHit && ray.HitTagIndex == 0) // 0 = Wall
            {
                float actualDistance = ray.HitFraction * rayLength;
                closestWallDistance = Mathf.Min(closestWallDistance, actualDistance);

                if (actualDistance < minSafeDistance)
                {
                    float dangerRatio = 1f - (actualDistance / minSafeDistance);
                    float scaledPenalty = wallProximityPenalty * Mathf.Pow(dangerRatio, 2) * Time.fixedDeltaTime;
                    AddReward(scaledPenalty);
                    recentWallPenaltyAccum += Mathf.Abs(scaledPenalty);
                    timeSinceLastNegativeReward = 0f;
                }

                if (actualDistance < 0.8f && rb.velocity.magnitude < 1f)
                {
                    AddReward(-0.1f * Time.fixedDeltaTime);
                    timeSinceLastNegativeReward = 0f;
                }
            }
        }

        sensor.AddObservation(Mathf.Clamp01(closestWallDistance / rayLength));
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float forwardAmount = actions.DiscreteActions[0] switch
        {
            1 => +1f,
            2 => -0.3f,
            _ => 0f
        };

        float turnAmount = Mathf.Clamp(actions.DiscreteActions[1] - 1, -1f, 1f) * 0.7f;

        carDriver.SetInputs(forwardAmount, turnAmount);

        // Step-wise movement rewards
        if (forwardAmount > 0.1f)
        {
            AddReward(forwardMovementBonus * Time.fixedDeltaTime * Mathf.Clamp01(rb.velocity.magnitude / carDriver.GetMaxSpeed()));
        }

        Transform nextCheckpoint = trackCheckPoints.GetNextCheckpoint(transform);
        if (nextCheckpoint != null)
        {
            float distanceBefore = Vector3.Distance(lastPosition, nextCheckpoint.position);
            float distanceAfter = Vector3.Distance(transform.position, nextCheckpoint.position);
            AddReward((distanceBefore - distanceAfter) * speedBonusMultiplier);

            Vector3 currentDirection = (nextCheckpoint.position - transform.position).normalized;
            float angleToCheckpoint = Vector3.SignedAngle(transform.forward, currentDirection, Vector3.up);
            AddReward((1f - Mathf.Abs(angleToCheckpoint) / 180f) * turnAlignmentBonus * Time.fixedDeltaTime);

            if (Mathf.Abs(angleToCheckpoint) > 10f)
            {
                float turnMatch = Mathf.Sign(angleToCheckpoint) == Mathf.Sign(turnAmount) ? 1f : -1f;
                AddReward(turnMatch * turnProgressBonus * Mathf.Abs(turnAmount));
            }
        }

        // Step penalty and smoothing
        AddReward(timePenalty * Time.fixedDeltaTime);
        recentWallPenaltyAccum = Mathf.Lerp(recentWallPenaltyAccum, 0f, 0.1f);
        timeSinceLastCheckpoint += Time.fixedDeltaTime;
        if (timeSinceLastCheckpoint > 20f) EndEpisode();

        lastPosition = transform.position;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Wall"))
        {
            AddReward(wallHitPenalty);
            rb.velocity *= 0.5f;
            rb.angularVelocity *= 0.5f;
            timeSinceLastNegativeReward = 0f;
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("Wall"))
        {
            float penalty = wallStayPenalty * Time.fixedDeltaTime;
            AddReward(penalty);
            recentWallPenaltyAccum += Mathf.Abs(penalty);
            timeSinceLastNegativeReward = 0f;
        }
    }

    private void TrackCheckPoints_OnCarCorrectCheckpoint(object sender, TrackCheckPoints.CarCheckpointEventArgs e)
    {
        if (e.carTransform == transform)
        {
            float reward = recentWallPenaltyAccum < 0.5f
                ? GetDynamicCheckpointReward()
                : GetDynamicCheckpointReward() * 0.25f;

            AddReward(reward);
            timeSinceLastCheckpoint = 0f;
            checkpointCount++;

            if (checkpointCount >= trackCheckPoints.GetCheckpointCount())
            {
                checkpointCount = 0;
                lapCount++;
                AddReward(lapCompleteReward);
                trackCheckPoints.ResetCheckpoint(transform);
            }
        }
    }

    private void TrackCheckPoints_OnCarWrongCheckpoint(object sender, TrackCheckPoints.CarCheckpointEventArgs e)
    {
        if (e.carTransform == transform)
        {
            AddReward(wrongCheckpointPenalty);
            timeSinceLastCheckpoint = 0f;
            timeSinceLastNegativeReward = 0f;
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var discreteActions = actionsOut.DiscreteActions;
        discreteActions[0] = Input.GetKey(KeyCode.UpArrow) ? 1 : Input.GetKey(KeyCode.DownArrow) ? 2 : 0;
        discreteActions[1] = Input.GetKey(KeyCode.RightArrow) ? 1 : Input.GetKey(KeyCode.LeftArrow) ? 2 : 0;
    }
}
