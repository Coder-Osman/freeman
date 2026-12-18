using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace Freeman
{
    // Allocated only for a perfect result. The chart, judge and live wall are untouched.
    internal sealed class ResultGyroscope : System.IDisposable
    {
        readonly Transform pivot, cradle, inner, flywheel;
        readonly Transform wave, contact;
        readonly Renderer reflection;
        readonly MaterialPropertyBlock footprint = new MaterialPropertyBlock();
        readonly Material blue, gold, pulse, radiance;
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly Vector2 strike;
        readonly ResultBreakup[] pieces;

        static Transform Node(Transform parent,string name)
        {
            var obj=new GameObject(name).transform;
            obj.SetParent(parent,false);
            return obj;
        }

        Transform Part(Transform owner,Mesh shape,Material finish)
        {
            if (!meshes.Contains(shape)) meshes.Add(shape);
            var t=Node(owner,shape.name);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=shape;
            var renderer=t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=finish;
            renderer.sortingOrder=12;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return t;
        }

        // Overlap soft samples along the actual rotating rim. Independent quads
        // cannot fold into spikes at the ends of an edge-on ellipse.
        void AddRadiance(Transform ring, float radius, float strength, bool cool=false)
        {
            int count=CeilToInt(2*PI*radius/.148f);
            var positions=new Vector3[count*4];
            var uv=new Vector3[count*4];
            var indices=new int[count*6];
            for (int i=0;i<count;i++)
            {
                float angle=i*(2*PI/count);
                int k=i*4;
                var centre=radius*new Vector3(Cos(angle),Sin(angle),0);
                for (int corner=0;corner<4;corner++)
                {
                    positions[k+corner]=centre;
                    uv[k+corner]=new Vector3((corner&1)==0?-1:1,corner<2?-1:1,cool?-strength:strength);
                }
                int j=i*6;
                indices[j]=k; indices[j+1]=k+2; indices[j+2]=k+1;
                indices[j+3]=k+1; indices[j+4]=k+2; indices[j+5]=k+3;
            }
            var mesh=new Mesh { name="Rim reflection", vertices=positions, triangles=indices };
            mesh.SetUVs(0,uv);
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*(2*radius+1.4f));
            Part(ring,mesh,radiance).GetComponent<Renderer>().sortingOrder=11;
        }

        public ResultGyroscope(Transform panel)
        {
            var shader=Resources.Load<Shader>("Freeman/GyroGlass");
            blue=new Material(shader);
            gold=new Material(shader);
            GyroGeometry.GlassPalette(blue,false);
            GyroGeometry.GlassPalette(gold,true);
            radiance=new Material(Resources.Load<Shader>("Freeman/GyroRadiance"));
            pulse=new Material(Resources.Load<Shader>("Freeman/GyroWave"));
            wave=RhythmStage.MakePrimitive("Landing wave",PrimitiveType.Quad,pulse,panel);
            wave.localScale=new Vector3(1000,720,1);
            wave.localPosition=Vector3.back;
            wave.GetComponent<Renderer>().sortingOrder=11;
            pivot=Node(panel,"Perfect gyroscope");
            pivot.localScale=Vector3.one*GyroMotion.Unit;
            var frame=Node(pivot,"Upright frame");
            frame.localPosition=Vector3.up*2.76f;
            cradle=Node(frame,"X cradle");
            inner=Node(cradle,"Z carriage");
            var spindle=Node(inner,"Spindle");
            spindle.localRotation=Quaternion.Euler(-90,0,0);
            flywheel=Node(spindle,"Flywheel");
            var outer=Part(frame,GyroGeometry.Gimbal(2.33f,.087f,.073f),blue);
            outer.localRotation=Quaternion.Euler(0,180,0);
            var equator=Part(cradle,GyroGeometry.Gimbal(1.897f,.064f,.053f),gold);
            equator.localRotation=Quaternion.Euler(90,0,0);
            var meridian=Part(inner,GyroGeometry.Gimbal(1.52f,.069f,.057f),blue);
            meridian.localRotation=Quaternion.Euler(0,90,0);
            AddRadiance(outer,2.33f,.64f,true);
            AddRadiance(meridian,1.52f,.46f,true);
            AddRadiance(equator,1.897f,.82f);
            AddRadiance(flywheel,1.09f,1.14f);
            Part(frame,GyroGeometry.Tip(),blue).localRotation=Quaternion.Euler(90,0,0);
            var bearing=GyroGeometry.Bearing();
            var axle=GyroGeometry.Axle();
            for (int sign=-1;sign<=1;sign+=2)
            {
                var lug=Part(frame,bearing,blue);
                lug.localPosition=Vector3.right*(sign*2.382f);
                lug.localScale=new Vector3(1.22f,1.22f,2.87f);
                lug.localRotation=Quaternion.Euler(0,sign*90,0);
                var joint=Part(cradle,bearing,gold);
                joint.localPosition=Vector3.forward*(sign*1.954f);
                joint.localScale=new Vector3(1,1,2.55f);
                joint.localRotation=Quaternion.Euler(0,sign<0?180:0,0);
                Part(spindle,axle,gold).localRotation=joint.localRotation;
            }
            var blade=GyroGeometry.Spoke();
            for(int i=0;i<3;i++)
                Part(flywheel,blade,gold).localRotation=Quaternion.AngleAxis(120*i,Vector3.forward);
            var index=GyroGeometry.Index();
            Part(flywheel,index,gold);
            Part(flywheel,index,gold).localRotation=Quaternion.AngleAxis(.088f*Rad2Deg,Vector3.back);
            var tap=Node(flywheel,"Tap rim");
            tap.localScale=new Vector3(1.172f,1.172f,.98f);
            tap.localPosition=Vector3.forward*.068f;
            Part(tap,GyroGeometry.TapRim(),gold);
            // The transparent lens is drawn last to keep the moving vanes visible.
            Part(tap,GyroGeometry.Lens(),gold).GetComponent<Renderer>().sortingOrder=13;

            // Project the physical contact point onto the panel for a centred player.
            var eye=panel.InverseTransformPoint(panel.parent.position);
            contact=RhythmStage.MakePrimitive("Tip reflection",PrimitiveType.Quad,pulse,panel);
            contact.localScale=new Vector3(124,16,1);
            reflection=contact.GetComponent<Renderer>();
            reflection.sortingOrder=11;
            strike=Vector3.LerpUnclamped(eye,GyroMotion.Rest,-eye.z/(GyroMotion.Rest.z-eye.z));
            pieces=ResultBreakup.Attach(panel,strike);
        }

        public void Show(float t)
        {
            float age=t-GyroMotion.Contact;
            float opacity=SmoothStep(0,1,t*GyroMotion.TravelSpeed/.32f);
            float flash=age<0?0:Exp(-age*15);
            pivot.gameObject.SetActive(opacity>.001f);
            GyroMotion.Sample(t,pivot,cradle,inner,flywheel);
            var tip=pivot.localPosition;
            float proximity=Exp(-12*(tip.y-GyroMotion.Rest.y)/(4.9f*GyroMotion.Unit));
            contact.gameObject.SetActive(proximity>.002f);
            footprint.SetVector("_Pulse",new Vector4(proximity,0,0,-1));
            reflection.SetPropertyBlock(footprint);
            tip.y=GyroMotion.Rest.y;
            // Re-project the tip after the panel rolls to keep its reflection attached.
            var panel=pivot.parent;
            var eye=panel.InverseTransformPoint(panel.parent.position);
            contact.localPosition=Vector3.LerpUnclamped(eye,tip,-eye.z/(tip.z-eye.z))+Vector3.back;
            // Express depth and the impact travelling up the frame in model units.
            float unit=pivot.TransformVector(Vector3.right).magnitude;
            var centre=pivot.TransformPoint(Vector3.up*2.76f);
            var origin=new Vector4(centre.x,centre.y,centre.z,1/unit);
            blue.SetVector("_Centre",origin);
            gold.SetVector("_Centre",origin);
            var light=new Vector4(opacity,flash,age,0);
            blue.SetVector("_Light",light);
            gold.SetVector("_Light",light);
            radiance.SetFloat("_Energy",opacity*(1+.35f*flash));
            foreach (var piece in pieces) piece.Sample(age);
            float waveAge=age*ResultWave.PlaybackSpeed;
            bool active=waveAge>=0 && waveAge<ResultWave.Travel;
            wave.gameObject.SetActive(active);
            if (active) pulse.SetVector("_Pulse",ResultWave.Pulse(strike,waveAge));
        }

        public void Hide()
        {
            foreach (var piece in pieces) piece.Sample(-1);
            pivot.gameObject.SetActive(false);
            wave.gameObject.SetActive(false);
            contact.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(blue); Object.Destroy(gold); Object.Destroy(pulse); Object.Destroy(radiance);
        }
    }
}
