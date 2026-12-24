using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Duvet : UdonSharpBehaviour
    {
        public RenderTexture state, scratch, shadow, inertia;
        [Tooltip("Experimental five-colour Vertex Block Descent. Off uses the original PBD solver.")]
        public bool useVBD;
        public Material solver;
        public Camera above, below;
        public Renderer cover;
        public Renderer button;
        public Texture2D spreadIcon, foldIcon;
        public ReflectionProbe room;
        private Material cloth;
        private Vector3 origin;
        private int left, right;
        private float reach, clock, wake, searchAt, shadeAt, depthAt, watchAt;
        private bool flat;
        private VRCPlayerApi visitor;
        private VRCPlayerApi[] players = new VRCPlayerApi[100];
        private Vector3[] watched = new Vector3[20];
        private bool nearby, localWasNear;

        public void _Lighting(){
            if(cloth)cloth.SetFloat("_Dusk",room.intensity<.01f ? 1 : 0);
        }

        void Start()
        {
            origin=transform.position;
            cloth=cover.material;
            _Lighting();
            solver.SetTexture("_Rest",cloth.GetTexture("_Rest"));
            solver.SetTexture("_Above",above.targetTexture);
            solver.SetTexture("_Below",below.targetTexture);
            Arrange();
        }

        public override void Interact()
        {
            flat=!flat;
            Arrange();
        }

        private void Arrange()
        {
            left=right=0;
            reach=clock=0;
            solver.SetFloat("_Flat",flat?1:0);
            if (button)
            {
                button.material.mainTexture = flat ? foldIcon : spreadIcon;
                InteractionText = flat ? "收拢被子" : "铺开被子";
            }
            VRCGraphics.Blit(scratch,state,solver,0);
            cloth.SetTexture("_State",state);
            cloth.SetTexture("_Contact",shadow);
            cloth.SetFloat("_Live",1);
            wake=Time.time+2f;
            depthAt=0;
            shadeAt=0;
        }

        public override void InputGrab(bool value,UdonInputEventArgs args)
        {
            if (!Utilities.IsValid(Networking.LocalPlayer) || !Networking.LocalPlayer.IsUserInVR()) return;
            bool first = args.handType==HandType.LEFT;
            if(value && Utilities.IsValid(Networking.LocalPlayer.GetPickupInHand(first?VRC_Pickup.PickupHand.Left:VRC_Pickup.PickupHand.Right))) return;
            if(first) left=value?2:0;
            else right=value?2:0;
            wake=Time.time+2;
        }

        public override void InputUse(bool value,UdonInputEventArgs args)
        {
            if (!Utilities.IsValid(Networking.LocalPlayer) || Networking.LocalPlayer.IsUserInVR()) return;
            if(value && Utilities.IsValid(Networking.LocalPlayer.GetPickupInHand(VRC_Pickup.PickupHand.Right))) return;
            right=value?2:0;
            reach=0;
            wake=Time.time+2;
        }

        private Vector4 Local(Vector3 p,int mode)
        {
            p-=origin;
            return new Vector4(p.x,p.y,p.z,mode);
        }

        // Tracking only wakes the simulation. The collision shape comes from
        // the visible player meshes, including clothing without physics colliders.
        private void Watch(int index,Vector3 point)
        {
            Vector3 d=point-origin;
            if(point==Vector3.zero || Mathf.Abs(d.x)>1.02f || Mathf.Abs(d.z)>1.28f ||
               d.y<-.65f || d.y>1.42f) point=Vector3.zero;
            if((watched[index]-point).sqrMagnitude<.0004f) return;
            watched[index]=point;
            wake=Time.time+1.65f;
        }

        private void MonitorPose(VRCPlayerApi player,int offset)
        {
            Watch(offset,player.GetPosition());
            Watch(offset+1,player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position);
            Watch(offset+2,player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position);
            Watch(offset+3,player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position);
            Watch(offset+4,player.GetBonePosition(HumanBodyBones.Hips));
            Watch(offset+5,player.GetBonePosition(HumanBodyBones.Chest));
            Watch(offset+6,player.GetBonePosition(HumanBodyBones.LeftLowerLeg));
            Watch(offset+7,player.GetBonePosition(HumanBodyBones.RightLowerLeg));
            Watch(offset+8,player.GetBonePosition(HumanBodyBones.LeftFoot));
            Watch(offset+9,player.GetBonePosition(HumanBodyBones.RightFoot));
        }

        private void FindVisitor()
        {
            if(VRCPlayerApi.GetPlayerCount()==1 && !Utilities.IsValid(visitor)){searchAt=Time.time+.35f;return;}
            VRCPlayerApi.GetPlayers(players);
            var last=visitor;
            visitor=null;
            float best=2.6f;
            int total=Mathf.Min(players.Length,VRCPlayerApi.GetPlayerCount());
            for(int i=0;i<total;i++){
                var p=players[i];
                if(!Utilities.IsValid(p) || p.isLocal) continue;
                float d=Vector3.Distance(p.GetPosition(),origin);
                if(d<best) { best=d; visitor=p; }
            }
            if(last!=visitor) wake=Time.time+1.65f;
            searchAt=Time.time+.35f;
        }

        // The authoritative state always ends in A. Both modes share the
        // same prediction, two self-contact passes and final friction.
        private void Step()
        {
            solver.SetInt("_VBD",useVBD?1:0);
            if(useVBD)
            {
                // Keep the inertial target fixed throughout both sweeps.
                VRCGraphics.Blit(state,inertia,solver,1);
                solver.SetTexture("_Inertia",inertia);
                for(int sweep=0;sweep<2;sweep++)
                {
                    for(int phase=0;phase<5;phase++)
                    {
                        solver.SetInt("_Phase",sweep==0?phase:4-phase);
                        if(phase==0 && sweep==0) VRCGraphics.Blit(inertia,scratch,solver,6);
                        else if(phase%2==0) VRCGraphics.Blit(state,scratch,solver,6);
                        else VRCGraphics.Blit(scratch,state,solver,6);
                    }
                    VRCGraphics.Blit(scratch,state,solver,sweep==0?3:5);
                }
                return;
            }
            VRCGraphics.Blit(state,scratch,solver,1);
            for(int i=0;i<3;i++)
            {
                VRCGraphics.Blit(scratch,state,solver,2);
                VRCGraphics.Blit(state,scratch,solver,i==2?3:2);
            }
            VRCGraphics.Blit(scratch,state,solver,5);
        }

        void LateUpdate()
        {
            var me=Networking.LocalPlayer;
            if(!Utilities.IsValid(me) || !Utilities.IsValid(cloth)) return;
            // Pose polling runs at 15 Hz. No per-frame tracking reads while asleep.
            if(Time.time>wake && Time.time<watchAt && Time.time<searchAt)return;
            if(Time.time>=searchAt) FindVisitor();
            var eyes=me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            bool near=Vector3.Distance(eyes.position,origin)<3.4f;
            if(!near) left=right=0;
            bool localNear=Vector3.Distance(me.GetPosition(),origin)<2.1f;
            bool present=localNear || Utilities.IsValid(visitor);
            if(present!=nearby || localWasNear!=localNear)
            {
                nearby=present;
                localWasNear=localNear;
                depthAt=0;
                wake=Time.time+1.65f;
            }
            if(Time.time>=watchAt)
            {
                if(localNear) MonitorPose(me,0);
                if(Utilities.IsValid(visitor)) MonitorPose(visitor,10);
                watchAt=Time.time+.066f;
            }
            if(left>0 || right>0) wake=Time.time+1.65f;
            if(Time.time>wake) { clock=0; return; }
            clock+=Mathf.Min(Time.deltaTime,.05f);
            if(clock<1f/60) return;
            if(present && Time.time>=depthAt)
            {
                above.Render();
                below.Render();
                depthAt=Time.time+.04f;
            }
            solver.SetFloat("_HasDepth",present?1:0);
            bool vr=me.IsUserInVR();
            Vector3 l=Vector3.zero, r=eyes.position, ray=Vector3.zero;
            if(vr)
            {
                l=me.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position;
                r=me.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position;
            }
            else
            {
                ray=eyes.rotation*Vector3.forward;
                if(right>0) reach=Mathf.Clamp(reach+Input.GetAxis("Mouse ScrollWheel")*.6f,-1.6f,1.6f);
            }
            solver.SetVector("_Aim",new Vector4(ray.x,ray.y,ray.z,reach));
            for(int tick=0;tick<3 && clock>=1f/60;tick++)
            {
                solver.SetVector("_Left",Local(l,left));
                solver.SetVector("_Right",Local(r,right));
                Step();
                if(left==2) left=1;
                if(right==2) right=1;
                clock-=1f/60;
            }
            if(Time.time>=shadeAt)
            {
                VRCGraphics.Blit(state,shadow,solver,4);
                shadeAt=Time.time+.065f;
            }
        }
    }
}
