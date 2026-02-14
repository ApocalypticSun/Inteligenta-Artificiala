using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CarDriver : MonoBehaviour 
{
    [Header("Movement Settings")]
    [SerializeField] private float motorForce = 700f;                  // Reduced for smoother acceleration
    [SerializeField] private float brakeForce = 2000f;                 // Softer braking
    [SerializeField] private float steeringForce = 100f;               // Less twitchy steering
    [SerializeField] private float maxSpeed = 15f;                     // Slightly reduced top speed
    [SerializeField] private float driftFactor = 0.9f;                 // Reduced drift/sliding
    [SerializeField] private float maxReverseSpeed = 8f;
    [SerializeField] private float dragOnGround = 4f;                  // More natural slowdown
    [SerializeField] private float angularDragOnGround = 6f;          // Smooth out sharp turns
    [SerializeField] private float speedSmoothTime = 0.25f;           // Smoother acceleration ramp
    [SerializeField] private float speedSteeringReduction = 1.2f;     // Reduces sharp turns at high speed

    private Rigidbody rb;
    private float currentSpeedInput;
    private float currentTurnInput;
    private float currentSpeed;
    private float speedSmoothVelocity;

    private void Awake() 
    {
        rb = GetComponent<Rigidbody>();
        ConfigureRigidbody();
    }

    private void ConfigureRigidbody()
    {
        rb.drag = dragOnGround;
        rb.angularDrag = angularDragOnGround;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.mass = 1500f;
    }

    public void SetInputs(float forwardAmount, float turnAmount) 
    {
        currentSpeedInput = Mathf.Clamp(forwardAmount, -1f, 1f);
        currentTurnInput = Mathf.Clamp(turnAmount, -1f, 1f);
    }

    private void FixedUpdate() 
    {
        ApplyMovement();
        ApplySteering();
        ApplyDrift();
    }

    private void ApplyMovement()
    {
        float targetSpeed = currentSpeedInput * (currentSpeedInput > 0f ? maxSpeed : maxReverseSpeed);
        currentSpeed = Mathf.SmoothDamp(currentSpeed, targetSpeed, ref speedSmoothVelocity, speedSmoothTime);

        float velocityForward = Vector3.Dot(rb.velocity, transform.forward);
        float speedDifference = currentSpeed - velocityForward;

        if (Mathf.Sign(currentSpeedInput) != Mathf.Sign(velocityForward) && Mathf.Abs(velocityForward) > 0.1f)
        {
            rb.AddForce(-rb.velocity.normalized * brakeForce * Time.fixedDeltaTime, ForceMode.Acceleration);
        }
        else
        {
            Vector3 forwardForce = transform.forward * motorForce * currentSpeedInput * Time.fixedDeltaTime;
            rb.AddForce(forwardForce, ForceMode.Acceleration);
        }
    }

    private void ApplySteering()
    {
        if (rb.velocity.magnitude < 1f) return; // Skip steering when car is nearly stopped

        float speedFactor = Mathf.Clamp01(rb.velocity.magnitude / maxSpeed);
        float steeringReduction = 1f + (speedFactor * speedSteeringReduction);
        float effectiveTurn = currentTurnInput * steeringForce * Time.fixedDeltaTime / steeringReduction;

        rb.AddTorque(transform.up * effectiveTurn, ForceMode.Acceleration);
    }

    private void ApplyDrift()
    {
        Vector3 forwardVelocity = transform.forward * Vector3.Dot(rb.velocity, transform.forward);
        Vector3 sidewaysVelocity = transform.right * Vector3.Dot(rb.velocity, transform.right) * driftFactor;
        rb.velocity = forwardVelocity + sidewaysVelocity;
    }

    public float GetSpeed()
    {
        return Vector3.Dot(rb.velocity, transform.forward);
    }

    public float GetMaxSpeed()
    {
        return maxSpeed;
    }

    public void SetMaxSpeed(float newSpeed)
    {
        maxSpeed = newSpeed;
    }

    public float GetNormalizedSpeed()
    {
        float speed = GetSpeed();
        return Mathf.Clamp(speed / (speed > 0 ? maxSpeed : maxReverseSpeed), -1f, 1f);
    }

    public float GetTurnInput()
    {
        return currentTurnInput;
    }

    public void StopCompletely()
    {
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        currentSpeed = 0f;
        currentSpeedInput = 0f;
        currentTurnInput = 0f;
    }
}
