using UnityEngine;
using UnityEngine.Animations;
using UdonSharp;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class RoomTool : UdonSharpBehaviour
    {
        public string kind;
        public Rigidbody body;
        public VRC_Pickup grip;
        public Transform moving, socket, spawn;
        public RoomTool insert, support;
        public RoomTool[] magnets;
        public RoomTool[] magnetPartners;
        public Renderer lamp;
        public AudioSource sound;
        public AudioClip down, up;
        public GameObject overlay;
        public Vector3 rest, pivot, axis, travel;
        public Quaternion orientation;
        public float degrees;
        public bool docked, throwable, magnet, resetOnDrop;
        public Animator partAnimator, socketAnimator;
        public ParentConstraint seatConstraint, magnetConstraint;
        [HideInInspector] public bool held;
        [HideInInspector] public RoomTool attached;
        [HideInInspector] public int side;
        [HideInInspector] public bool pulled;
        [HideInInspector] public float since;
        public Transform probeRed, probeBlack, spot;
        public Renderer leads;
        public FlexLead lead;

        private bool pressing, open, touched, lostPin, worn;
        private int swatchStep, lastNotch;
        private bool latchSounded;
        private float lockUntil, flash, wearTime, swingUntil, nextRay;
        private Vector3 previousPoint, releaseVelocity, releaseSpin;
        private Quaternion previousRotation;
        private float lastSample;
        private bool queued, watching, handContact, hasAction;

        private void SampleMotion()
        {
            float dt = Time.time - lastSample;
            Vector3 p = transform.TransformPoint(body.centerOfMass);
            if (dt < .001f)
            {
                if ((p - previousPoint).sqrMagnitude < 1e-9f) return;
                dt = Mathf.Max(.008f, Time.deltaTime);
            }
            Quaternion q = transform.rotation;
            Quaternion d = q * Quaternion.Inverse(previousRotation);
            float f = 1 - Mathf.Exp(-dt * 32);
            releaseVelocity = Vector3.Lerp(releaseVelocity, Vector3.ClampMagnitude((p - previousPoint) / dt, 9), f);
            releaseSpin = Vector3.Lerp(releaseSpin, Vector3.ClampMagnitude(new Vector3(d.x, d.y, d.z) * (Mathf.Sign(d.w) * 2 / dt), 24), f);
            previousPoint = p; previousRotation = q; lastSample = Time.time;
        }

        private void Focus()
        {
            if (Time.time < nextRay) return;
            nextRay = Time.time + (held ? .033f : .3f);
            Vector3 center = transform.TransformPoint(new Vector3(-.02917f, .04094f, -.04851f));
            Vector3 normal = transform.TransformDirection(new Vector3(-.2571f, .8561f, -.4484f));
            Vector3 source = new Vector3(1.54f, 2.43f, 1.79f) - center;
            float dot = Mathf.Abs(Vector3.Dot(normal, source.normalized));
            RaycastHit hit;
            int mask = (1 << 0) | (1 << 11);
            if (dot > .32f && !Physics.Raycast(center, source.normalized, source.magnitude - .07f, mask, QueryTriggerInteraction.Ignore)
                && Physics.Raycast(center, -source.normalized, out hit, .6f, mask, QueryTriggerInteraction.Ignore))
            {
                spot.gameObject.SetActive(true);
                spot.SetPositionAndRotation(hit.point + hit.normal * .001f, Quaternion.LookRotation(-hit.normal));
                float size = .05f + .19f * Mathf.Abs(hit.distance - .14f);
                spot.localScale = new Vector3(size * dot, size, 1);
            }
            else spot.gameObject.SetActive(false);
        }

        private void SyncMeterLeads()
        {
            if (!leads || !probeRed || !probeBlack) return;
            Vector3 redRest = new Vector3(.09f, .006f, .069f);
            Vector3 blackRest = new Vector3(.084f, .006f, .047f);
            Vector3 a = probeRed.localPosition + probeRed.localRotation * redRest - redRest;
            Vector3 b = probeBlack.localPosition + probeBlack.localRotation * blackRest - blackRest;
            leads.material.SetVector("_RedDrop", a);
            leads.material.SetVector("_BlackDrop", b);
        }

        private void Play(AudioClip clip)
        {
            if (sound && clip) sound.PlayOneShot(clip);
        }

        private void Freeze(bool fixedPose)
        {
            body.useGravity = !fixedPose;
            body.isKinematic = fixedPose;
        }

        private void Home()
        {
            if (throwable) GetComponent<Collider>().isTrigger = false;
            Freeze(true);
            attached = null;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            if (seatConstraint) seatConstraint.constraintActive = false;
            transform.SetPositionAndRotation(rest, orientation);
        }

        public override void OnPickup()
        {
            Wake();
            WakeParts();
            if (lead) lead.Begin();
            held = true;
            since = Time.time;
            attached = null;
            docked = false;
            pulled = true;
            lockUntil = Time.time + .18f;
            if (seatConstraint) seatConstraint.constraintActive = false;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            if ((kind == "Pouch" || kind == "Meter") && partAnimator) partAnimator.SetBool("Held", true);
            previousPoint = transform.TransformPoint(body.centerOfMass);
            previousRotation = transform.rotation;
            lastSample = Time.time;
            releaseVelocity = releaseSpin = Vector3.zero;
            if (throwable)
            {
                GetComponent<Collider>().isTrigger = false;
                // ClientSim applies the hand impulse before OnDrop, while the grip is still connected.
                body.isKinematic = !grip.IsHeld;
                body.useGravity = false;
            }
            else Freeze(true);
        }

        public override void OnDrop()
        {
            Wake();
            WakeParts();
            if (lead) lead.End();
            held = false;
            pressing = false;
            if (partAnimator)
            {
                if (kind == "Pouch" || kind == "Meter")
                {
                    partAnimator.SetBool("Held", false);
                    swingUntil = Time.time + .35f;
                }
                else if (kind == "Crimper")
                {
                    partAnimator.SetBool("Press", false);
                    partAnimator.SetFloat("Speed", 0f);
                }
                else if (kind != "Case" && kind != "Swatch")
                {
                    partAnimator.SetBool("Active", false);
                    partAnimator.SetBool("Analog", false);
                }
            }
            if (kind == "TI84" && lamp) lamp.material.SetFloat("_On", 0);
            if (kind == "Quest" && worn) return;
            if (resetOnDrop) Home();
            else if (socket && pulled && Vector3.Distance(transform.position, socket.position) < .065f) Seat();
            else if (throwable)
            {
                SampleMotion();
                Freeze(false);
                // Resolve a deliberate close placement before the next physics step can separate the faces.
                if (magnet && Time.time >= lockUntil)
                {
                    Attraction();
                    if (body.isKinematic) return;
                }
                if (body.velocity.sqrMagnitude < .015f) body.velocity = releaseVelocity;
                if (body.angularVelocity.sqrMagnitude < .015f) body.angularVelocity = releaseSpin;
                body.velocity = Vector3.ClampMagnitude(body.velocity, 10);
                body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, 24);
                body.WakeUp();
            }
        }

        public void Seat()
        {
            if (!socket) return;
            Wake();
            pulled = false;
            if (held) grip.Drop();
            docked = true;
            GetComponent<Collider>().isTrigger = true;
            Freeze(true);
            grip.pickupable = kind != "Tray" && kind != "Driver";
            if (!grip.pickupable) GetComponent<Collider>().enabled = false;
            if (socketAnimator) socketAnimator.SetBool("Ejected", false);
            if (seatConstraint) seatConstraint.constraintActive = true;
            Play(up);
        }

        public void Eject()
        {
            if (!docked) return;
            Wake();
            docked = false;
            pulled = false;
            grip.pickupable = true;
            GetComponent<Collider>().enabled = true;
            GetComponent<Collider>().isTrigger = true;
            since = Time.time;
            if (seatConstraint) seatConstraint.constraintActive = true;
            if (socketAnimator) socketAnimator.SetBool("Ejected", true);
            Play(down);
        }

        public override void OnPickupUseDown()
        {
            pressing = true;
            if (kind == "Sleeve" || kind == "Tray") insert.Eject();
            if (kind == "Case")
            {
                open = !open;
                if (partAnimator) partAnimator.SetBool("Active", open);
                if (open)
                {
                    insert.gameObject.SetActive(true);
                    insert.Seat();
                }
                else
                {
                    if (insert.held) insert.grip.Drop();
                    insert.gameObject.SetActive(false);
                }
                Play(open ? down : up);
                return;
            }
            if (kind == "Swatch")
            {
                swatchStep = (swatchStep + 1) % 8;
                if (partAnimator) partAnimator.SetInteger("Step", swatchStep);
                Play(down);
                return;
            }
            if (kind == "Crimper")
            {
                if (partAnimator)
                {
                    partAnimator.SetBool("Press", true);
                    partAnimator.SetFloat("Speed", 1f);
                }
                return;
            }
            if (kind == "TI84")
            {
                if (partAnimator) partAnimator.SetBool("Active", true);
                if (lamp)
                {
                    lamp.material.SetFloat("_Begin", Time.time);
                    lamp.material.SetFloat("_On", 1);
                }
                Play(down);
                return;
            }
            if (partAnimator && kind != "Pouch" && kind != "Meter")
                partAnimator.SetBool("Active", true);
            if (kind == "Scissors" || kind == "Dragon") Play(down);
        }

        public override void OnPickupUseUp()
        {
            pressing = false;
            if (kind == "Crimper")
            {
                if (partAnimator)
                {
                    partAnimator.SetBool("Press", false);
                    partAnimator.SetFloat("Speed", 0f);
                }
                return;
            }
            if (kind == "TI84")
            {
                if (partAnimator) partAnimator.SetBool("Active", false);
                if (lamp) lamp.material.SetFloat("_On", 0);
                Play(up);
                return;
            }
            if (partAnimator && kind != "Case" && kind != "Swatch" && kind != "Pouch" && kind != "Meter")
                partAnimator.SetBool("Active", false);
        }

        private void ActivateMagnetConstraint(RoomTool target, int face)
        {
            if (!magnetConstraint || magnetPartners == null) return;
            int slot = -1;
            for (int i = 0; i < magnetPartners.Length; i++)
            {
                if (magnetPartners[i] == target) { slot = i; break; }
            }
            if (slot < 0) return;
            int activeIdx = slot * 2 + (face > 0 ? 0 : 1);
            int count = magnetConstraint.sourceCount;
            for (int i = 0; i < count; i++)
            {
                ConstraintSource src = magnetConstraint.GetSource(i);
                src.weight = i == activeIdx ? 1f : 0f;
                magnetConstraint.SetSource(i, src);
            }
            magnetConstraint.constraintActive = true;
        }

        private void Attraction()
        {
            if (held || Time.time < lockUntil) return;
            if (attached) return; // ParentConstraint drives attached pose natively.
            if (Vector3.Distance(transform.position, rest) < .024f && !body.isKinematic)
            {
                Home();
                return;
            }
            if (body.isKinematic) return;
            for (int i = 0; i < magnets.Length; i++)
            {
                RoomTool m = magnets[i];
                if (m == this || m.attached == this || (m.attached && m.attached.attached == this)) continue;
                if (Vector3.Distance(m.transform.position, transform.position) > .043f) continue;
                int face = Vector3.Dot(transform.position - m.transform.position, m.transform.up) > 0 ? 1 : -1;
                for (int j = 0; j < magnets.Length; j++)
                {
                    RoomTool other = magnets[j];
                    if (other.attached == m && other.side == face) face = -face;
                    if (m.attached == other && m.side == face) face = -face;
                    if (other.attached == this && other.side == -face) face = -face;
                }
                bool full = false;
                for (int j = 0; j < magnets.Length; j++)
                {
                    RoomTool other = magnets[j];
                    if (other.attached == m && other.side == face) full = true;
                    if (m.attached == other && m.side == face) full = true;
                    if (other.attached == this && other.side == -face) full = true;
                }
                if (full) continue;
                attached = m; side = face;
                GetComponent<Collider>().isTrigger = true;
                Freeze(true);
                ActivateMagnetConstraint(m, face);
                break;
            }
        }

        private void Wear()
        {
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player)) return;
            var head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            if (!worn && held && Vector3.Distance(head.position, transform.position) < .16f)
            {
                worn = true; wearTime = Time.time; grip.Drop(); overlay.SetActive(true);
            }
            if (!worn) return;
            overlay.transform.SetPositionAndRotation(head.position + head.rotation * Vector3.forward * .24f, head.rotation);
            if (Time.time - wearTime > 1.7f)
            {
                worn = false; overlay.SetActive(false); Home();
                player.TeleportTo(spawn.position, spawn.rotation);
            }
        }

        private void Start()
        {
            hasAction = partAnimator || moving || socket || magnet || spot || lamp || overlay;
            handContact = kind == "Dragon" && Utilities.IsValid(Networking.LocalPlayer) && Networking.LocalPlayer.IsUserInVR();
            if (seatConstraint) seatConstraint.constraintActive = docked;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            if (handContact || spot) Wake();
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
            if (magnet) for (int i = 0; i < magnets.Length; i++) magnets[i].Wake();
        }

        private bool InMotion(RoomTool tool)
        {
            return tool.held || (!tool.body.isKinematic && !tool.body.IsSleeping());
        }

        private bool NeedsProximityCheck()
        {
            // Loose sleeping magnets or sockets still check if the partner is brought close.
            if (!body.isKinematic)
            {
                if (socket && kind != "Caliper" && (InMotion(support) || (support.docked && support.support && InMotion(support.support)))) return true;
                if (magnet) for (int i = 0; i < magnets.Length; i++) if (magnets[i] != this && InMotion(magnets[i])) return true;
            }
            return false;
        }

        public void _Watch()
        {
            watching = false;
            if (!gameObject.activeInHierarchy || queued) return;
            if (spot) { nextRay = 0; Focus(); }
            if (!body.isKinematic)
            {
                if (transform.position.y < -.45f) { Home(); return; }
                if (!body.IsSleeping()) { Wake(); WakeParts(); return; }
            }
            Watch();
        }

        private void Watch()
        {
            if (watching || (!spot && body.isKinematic)) return;
            watching = true;
            SendCustomEventDelayedSeconds(nameof(_Watch), .3f);
        }

        public void _Tick()
        {
            queued = false;
            if (!gameObject.activeInHierarchy) return;
            if (held && throwable) SampleMotion();
            if (!held && !body.isKinematic && transform.position.y < -.45f) Home();
            if (hasAction) Animate();
            bool meterSettling = kind == "Meter" && Time.time < swingUntil;
            if (held || worn || meterSettling || handContact || (!body.isKinematic && !body.IsSleeping()) ||
                ((socket || magnet) && NeedsProximityCheck())) Wake();
            else Watch();
        }

        private void Animate()
        {
            if (magnet) { Attraction(); return; }
            if (socket && !held && !docked && pulled && kind != "Caliper" &&
                Time.time > lockUntil && Vector3.Distance(transform.position, socket.position) < .045f)
            {
                Seat();
            }
            if (kind == "Quest" && (held || worn)) { Wear(); return; }
            if (kind == "Pins" && held && !lostPin && Time.time - since > 4) { moving.gameObject.SetActive(false); lostPin = true; }
            if (kind == "Tracker" || kind == "Meter")
            {
                bool on = held && pressing;
                if (kind == "Tracker") on = on && Time.time % .6f < .28f;
                if (lamp && on != (flash > 0)) { lamp.material.SetFloat("_On", on ? 1 : 0); flash = on ? 1 : 0; }
            }
            if (spot) { Focus(); return; }
            if (kind == "Meter" && (held || Time.time < swingUntil)) { SyncMeterLeads(); return; }
            if (!partAnimator) return;

            // VR hand-touch clicker for Dragon when sitting on the desk
            if (kind == "Dragon" && !held && Utilities.IsValid(Networking.LocalPlayer))
            {
                Vector3 top = transform.position + transform.up * .056f;
                var player = Networking.LocalPlayer;
                bool contact = player.IsUserInVR() && Vector3.Dot(transform.up, Vector3.up) > .93f &&
                    (Vector3.Distance(top, player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position) < .055f ||
                     Vector3.Distance(top, player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position) < .055f);
                if (contact != touched)
                {
                    touched = contact;
                    if (contact) Play(down);
                    partAnimator.SetBool("Active", contact);
                }
                return;
            }

            // Crimper ratchet SFX synchronized with Animator state
            if (kind == "Crimper" && held)
            {
                var st = partAnimator.GetCurrentAnimatorStateInfo(0);
                if (st.IsName("Ratcheting"))
                {
                    int notch = (int)(Mathf.Clamp01(st.normalizedTime) * 5f);
                    if (notch > lastNotch) { lastNotch = notch; Play(down); }
                }
                else if (st.IsName("Latched"))
                {
                    if (!latchSounded) { latchSounded = true; Play(up); }
                }
                else if (st.IsName("Open"))
                {
                    lastNotch = 0;
                    latchSounded = false;
                }
                return;
            }

            // VR analog index trigger support for trigger-driven articulated tools
            if (held && kind != "Case" && kind != "Swatch" && kind != "Pouch" && kind != "Meter" && kind != "Crimper" &&
                Utilities.IsValid(Networking.LocalPlayer) && Networking.LocalPlayer.IsUserInVR())
            {
                float trigger = grip.currentHand == VRC_Pickup.PickupHand.Left
                    ? Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger")
                    : Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger");
                if (trigger > .025f && trigger < .98f)
                {
                    partAnimator.SetBool("Analog", true);
                    partAnimator.SetFloat("Depth", trigger);
                    if (kind == "TI84" && lamp) lamp.material.SetFloat("_On", trigger >= .5f ? 1 : 0);
                }
                else
                {
                    partAnimator.SetBool("Analog", false);
                }
            }
        }
    }
}
