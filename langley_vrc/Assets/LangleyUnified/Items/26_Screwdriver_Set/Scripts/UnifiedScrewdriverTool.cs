using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Physics-ejecting 3-stage precision screwdriver (Sleeve -> Tray -> Driver).
    /// - All 3 pieces ignore physics collisions with one another so they slide back in cleanly without blocking.
    /// - Ejects straight along the outer casing's longitudinal axis with velocity & gravity.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedScrewdriverTool : UdonSharpBehaviour
    {
        public string kind; // "Sleeve", "Tray", or "Driver"
        public Rigidbody body;
        public VRC_Pickup grip;
        public Transform socket;
        public UnifiedScrewdriverTool insert;
        public UnifiedScrewdriverTool support;
        public Collider[] ignorePeers;
        public AudioSource sound;
        public AudioClip down, up;
        public Vector3 rest;
        public Quaternion orientation;
        public bool docked;
        public ParentConstraint seatConstraint;
        public Vector3 ejectLocalAxis = Vector3.up;
        public float ejectSpeed = 1.65f;
        public float ejectClearance = 0.085f;

        [HideInInspector] public bool held;
        [HideInInspector] public bool pulled;
        [HideInInspector] public float since;

        private float lockUntil;
        private Vector3 previousPoint, releaseVelocity, releaseSpin;
        private Quaternion previousRotation;
        private float lastSample;
        private bool queued, watching;

        private void Start()
        {
            ApplyIgnorePeers();
            if (seatConstraint) seatConstraint.constraintActive = docked;
            if (docked)
            {
                Freeze(true);
                var col = GetComponent<Collider>();
                if (col) { col.isTrigger = true; col.enabled = false; }
                if (grip) grip.pickupable = false;
            }
        }

        private void ApplyIgnorePeers()
        {
            var myCol = GetComponent<Collider>();
            if (!myCol || ignorePeers == null) return;
            for (int i = 0; i < ignorePeers.Length; i++)
            {
                if (ignorePeers[i] && ignorePeers[i] != myCol)
                    Physics.IgnoreCollision(myCol, ignorePeers[i], true);
            }
        }

        private void Play(AudioClip clip)
        {
            if (sound && clip) sound.PlayOneShot(clip);
        }

        private void Freeze(bool fixedPose)
        {
            if (!body) return;
            body.useGravity = !fixedPose;
            body.isKinematic = fixedPose;
        }

        private void SampleMotion()
        {
            if (!body) return;
            float dt = Time.time - lastSample;
            Vector3 p = transform.TransformPoint(body.centerOfMass);
            if (dt < 0.001f)
            {
                if ((p - previousPoint).sqrMagnitude < 1e-9f) return;
                dt = Mathf.Max(0.008f, Time.deltaTime);
            }
            Quaternion q = transform.rotation;
            Quaternion d = q * Quaternion.Inverse(previousRotation);
            float f = 1f - Mathf.Exp(-dt * 32f);
            releaseVelocity = Vector3.Lerp(releaseVelocity, Vector3.ClampMagnitude((p - previousPoint) / dt, 9f), f);
            releaseSpin = Vector3.Lerp(releaseSpin, Vector3.ClampMagnitude(new Vector3(d.x, d.y, d.z) * (Mathf.Sign(d.w) * 2f / dt), 24f), f);
            previousPoint = p;
            previousRotation = q;
            lastSample = Time.time;
        }

        private void Home()
        {
            var col = GetComponent<Collider>();
            if (col) { col.enabled = true; col.isTrigger = false; }
            ApplyIgnorePeers();
            Freeze(true);
            if (seatConstraint) seatConstraint.constraintActive = false;
            transform.SetPositionAndRotation(rest, orientation);
            if (grip) grip.pickupable = true;
        }

        public override void OnPickup()
        {
            Wake();
            WakeParts();
            held = true;
            since = Time.time;
            docked = false;
            pulled = true;
            lockUntil = Time.time + 0.25f;
            if (seatConstraint) seatConstraint.constraintActive = false;
            if (body)
            {
                previousPoint = transform.TransformPoint(body.centerOfMass);
                previousRotation = transform.rotation;
                lastSample = Time.time;
                releaseVelocity = releaseSpin = Vector3.zero;
                var col = GetComponent<Collider>();
                if (col) { col.enabled = true; col.isTrigger = false; }
                ApplyIgnorePeers();
                body.isKinematic = !(grip && grip.IsHeld);
                body.useGravity = false;
            }
        }

        public override void OnDrop()
        {
            Wake();
            WakeParts();
            held = false;
            if (socket && pulled && Vector3.Distance(transform.position, socket.position) < 0.075f)
            {
                Seat();
                return;
            }
            SampleMotion();
            Freeze(false);
            if (body)
            {
                if (body.velocity.sqrMagnitude < 0.015f) body.velocity = releaseVelocity;
                if (body.angularVelocity.sqrMagnitude < 0.015f) body.angularVelocity = releaseSpin;
                body.velocity = Vector3.ClampMagnitude(body.velocity, 10f);
                body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, 24f);
                body.WakeUp();
            }
        }

        public void Seat()
        {
            if (!socket) return;
            Wake();
            pulled = false;
            if (held && grip) grip.Drop();
            docked = true;
            Freeze(true);
            var col = GetComponent<Collider>();
            if (col)
            {
                col.isTrigger = true;
                col.enabled = false;
            }
            if (grip) grip.pickupable = false;
            if (seatConstraint) seatConstraint.constraintActive = true;
            transform.SetPositionAndRotation(socket.position, socket.rotation);
            Play(up);
        }

        /// <summary>
        /// Physically launches this inner screwdriver piece straight along the outer casing's open axis.
        /// </summary>
        public void Eject(Vector3 inheritVel)
        {
            if (!docked) return;
            Wake();
            WakeParts();
            docked = false;
            pulled = true;
            since = Time.time;
            lockUntil = Time.time + 0.55f;

            // Launch strictly along the parent casing's configured ejection axis
            Transform refTr = support ? support.transform : (socket ? socket : transform);
            Vector3 ejectDir = refTr.TransformDirection(ejectLocalAxis).normalized;
            Vector3 basePos = socket ? socket.position : transform.position;
            Quaternion launchRot = socket ? socket.rotation : transform.rotation;
            Vector3 launchPos = basePos + ejectDir * ejectClearance;

            if (seatConstraint) seatConstraint.constraintActive = false;
            transform.SetPositionAndRotation(launchPos, launchRot);

            var col = GetComponent<Collider>();
            if (col)
            {
                col.enabled = true;
                col.isTrigger = false;
            }
            ApplyIgnorePeers();
            if (grip) grip.pickupable = true;

            Freeze(false);
            if (body)
            {
                body.position = launchPos;
                body.rotation = launchRot;
                body.velocity = Vector3.ClampMagnitude(ejectDir * ejectSpeed + inheritVel, 8f);
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
            Play(down);
        }

        public override void OnPickupUseDown()
        {
            if (insert && insert.docked)
            {
                SampleMotion();
                insert.Eject(releaseVelocity);
            }
        }

        public void Wake()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Tick), 1, EventTiming.LateUpdate);
        }

        private void WakeParts()
        {
            if (insert && insert.gameObject.activeInHierarchy)
            {
                insert.Wake();
                if (insert.insert) insert.insert.Wake();
            }
        }

        private bool InMotion(UnifiedScrewdriverTool tool)
        {
            return tool && (tool.held || (tool.body && !tool.body.isKinematic && !tool.body.IsSleeping()));
        }

        private bool NeedsProximityCheck()
        {
            if (body && !body.isKinematic && socket && support)
            {
                if (InMotion(support) || (support.docked && support.support && InMotion(support.support)))
                    return true;
            }
            return false;
        }

        public void _Watch()
        {
            watching = false;
            if (!gameObject.activeInHierarchy || queued) return;
            if (body && !body.isKinematic)
            {
                if (transform.position.y < -0.45f) { if (socket) Seat(); else Home(); return; }
                if (!body.IsSleeping()) { Wake(); WakeParts(); return; }
            }
            Watch();
        }

        private void Watch()
        {
            if (watching || (body && body.isKinematic)) return;
            watching = true;
            SendCustomEventDelayedSeconds(nameof(_Watch), 0.3f);
        }

        public void _Tick()
        {
            queued = false;
            if (!gameObject.activeInHierarchy) return;
            if (held) SampleMotion();
            if (!held && body && !body.isKinematic && transform.position.y < -0.45f)
            {
                if (socket) Seat();
                else Home();
                return;
            }
            if (socket && !held && !docked && pulled && Time.time > lockUntil &&
                Vector3.Distance(transform.position, socket.position) < 0.058f)
            {
                Seat();
                return;
            }
            if (held || (body && !body.isKinematic && !body.IsSleeping()) || NeedsProximityCheck())
                Wake();
            else
                Watch();
        }
    }
}
