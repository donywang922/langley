using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Controls the ASUS TUF F15 laptop Orbbec Gemini 335 4-panel viewer:
    /// Color (RGB camera), Depth (Depth RenderTexture), Left IR dot-matrix, and real-time IMU (Accel + Gyro)
    /// derived directly from the Gemini camera transform's gravity vector, acceleration, and angular velocity.
    /// Zero Update() overhead when laptop lid is closed.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedOrbbecLaptop : UdonSharpBehaviour
    {
        public Animator animator;
        public Transform lidPivot;
        public Camera rgbCamera;
        public Camera depthCamera;
        public Transform geminiSensor;
        public Renderer screen;

        private Material panel;
        private bool power;
        private bool loopQueued;
        private Vector3 prevPos;
        private Vector3 prevVel;
        private Quaternion prevRot;
        private float prevTime;
        private Vector3 smoothAccel;
        private Vector3 smoothGyro;

        private void Start()
        {
            if (screen) panel = screen.material;
            if (panel) panel.SetFloat("_On", 0f);
            if (rgbCamera) rgbCamera.enabled = false;
            if (depthCamera) depthCamera.enabled = false;
            if (geminiSensor)
            {
                prevPos = geminiSensor.position;
                prevRot = geminiSensor.rotation;
            }
            prevTime = Time.time;
        }

        public override void Interact()
        {
            power = !power;
            if (rgbCamera) rgbCamera.enabled = power;
            if (depthCamera) depthCamera.enabled = power;
            if (animator) animator.SetBool("Open", power);
            if (panel) panel.SetFloat("_On", power ? 1f : 0f);

            if (power)
            {
                if (geminiSensor)
                {
                    prevPos = geminiSensor.position;
                    prevRot = geminiSensor.rotation;
                    prevVel = Vector3.zero;
                    smoothAccel = geminiSensor.InverseTransformDirection(Vector3.down * 9.81f);
                    smoothGyro = Vector3.zero;
                }
                prevTime = Time.time;
                PushImu(0.016f);
                QueueLoop();
            }
        }

        private void QueueLoop()
        {
            if (loopQueued || !power) return;
            loopQueued = true;
            SendCustomEventDelayedFrames(nameof(_UpdateImu), 2);
        }

        public void _UpdateImu()
        {
            loopQueued = false;
            if (!power) return;
            float now = Time.time;
            float dt = Mathf.Clamp(now - prevTime, 0.008f, 0.1f);
            prevTime = now;
            PushImu(dt);
            QueueLoop();
        }

        private void PushImu(float dt)
        {
            if (!panel || !geminiSensor) return;
            Vector3 curPos = geminiSensor.position;
            Quaternion curRot = geminiSensor.rotation;

            Vector3 vel = (curPos - prevPos) / dt;
            Vector3 worldLinAcc = (vel - prevVel) / dt;
            worldLinAcc = Vector3.ClampMagnitude(worldLinAcc, 25f);

            // Real IMU accelerometer reads specific force = (a_linear + g_down) in sensor local coordinates
            Vector3 localAcc = geminiSensor.InverseTransformDirection(Vector3.down * 9.81f - worldLinAcc);
            smoothAccel = Vector3.Lerp(smoothAccel, localAcc, 0.35f);

            // Real IMU gyroscope reads angular velocity (rad/s) in sensor local coordinates (pure quaternion math, 100% Udon-safe)
            Quaternion deltaRot = Quaternion.Inverse(prevRot) * curRot;
            if (deltaRot.w < 0f)
            {
                deltaRot.x = -deltaRot.x;
                deltaRot.y = -deltaRot.y;
                deltaRot.z = -deltaRot.z;
                deltaRot.w = -deltaRot.w;
            }
            float sinHalf = Mathf.Sqrt(deltaRot.x * deltaRot.x + deltaRot.y * deltaRot.y + deltaRot.z * deltaRot.z);
            Vector3 localGyro = Vector3.zero;
            if (sinHalf > 0.0001f)
            {
                float angleRad = 2f * Mathf.Atan2(sinHalf, deltaRot.w);
                localGyro = new Vector3(deltaRot.x, deltaRot.y, deltaRot.z) * (angleRad / (sinHalf * dt));
            }
            localGyro = Vector3.ClampMagnitude(localGyro, 15f);
            smoothGyro = Vector3.Lerp(smoothGyro, localGyro, 0.4f);

            prevPos = curPos;
            prevVel = vel;
            prevRot = curRot;

            // Realistic micro sensor noise matching Orbbec Gemini 335 BMI088 IMU (~25.6 C)
            float t = Time.time;
            float naX = Mathf.Sin(t * 27.1f) * 0.012f;
            float naY = Mathf.Cos(t * 31.7f) * 0.014f;
            float naZ = Mathf.Sin(t * 23.3f + 1.1f) * 0.011f;
            float ngX = Mathf.Sin(t * 19.3f) * 0.0035f;
            float ngY = Mathf.Cos(t * 29.9f) * 0.0035f;
            float ngZ = Mathf.Sin(t * 17.7f + 2.3f) * 0.0035f;

            panel.SetVector("_ImuAccel", new Vector4(smoothAccel.x + naX, smoothAccel.y + naY, smoothAccel.z + naZ, 25.63f));
            panel.SetVector("_ImuGyro", new Vector4(smoothGyro.x + ngX, smoothGyro.y + ngY, smoothGyro.z + ngZ, t));
        }
    }
}
