using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

namespace Freeman
{
    // Typeset once per mesh build, before ResultBreakup moves the finished quads.
    [DisallowMultipleComponent]
    internal sealed class ResultDigits : BaseMeshEffect
    {
        public bool Score { get; set; }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount<4) return;
            int n=mesh.currentVertCount/4;
            var label=(Text)graphic;
            bool percent=Score && label.text.EndsWith("%");
            UIVertex a=default, b=default, v=default;
            mesh.PopulateUIVertex(ref a,0);
            mesh.PopulateUIVertex(ref b,2);
            float baseline=Min(a.position.y,b.position.y);
            Vector2 halfTexel=label.mainTexture.texelSize*.5f;
            for (int k=0;k<n;k++)
            {
                mesh.PopulateUIVertex(ref a,4*k);
                mesh.PopulateUIVertex(ref b,4*k+2);
                Vector3 centre=(a.position+b.position)*.5f;
                bool suffix=percent && k==n-1;
                float size=suffix ? .53f : 1;
                float tracking=Score ? -2.6f*k : 0;
                float width=Abs(a.position.x-b.position.x);
                Vector3 anchor=centre;
                anchor.x+=tracking+(suffix?6-width*(1-size)*.5f:0);
                if (suffix) anchor.y=baseline+(centre.y-baseline)*size;
                for (int corner=0;corner<4;corner++)
                {
                    int j=4*k+corner;
                    mesh.PopulateUIVertex(ref v,j);
                    // Clamp bilinear footprints to this digit in the dynamic atlas.
                    // Otherwise a neighbouring glyph can leave a hairline on a moving edge.
                    var uvMid=(a.uv0+b.uv0)*.5f;
                    v.uv0.x=MoveTowards(v.uv0.x,uvMid.x,halfTexel.x);
                    v.uv0.y=MoveTowards(v.uv0.y,uvMid.y,halfTexel.y);
                    v.position=anchor+(v.position-centre)*size;
                    if (suffix) v.color=new Color32(207,233,255,255);
                    mesh.SetUIVertex(v,j);
                }
            }
        }
    }

    // Panel recoil and expanding light share the same contact clock.
    internal sealed class ResultWave : System.IDisposable
    {
        const float Range = 1160;
        public const float Travel = .48f, PlaybackSpeed = .65f;
        readonly Material material = new Material(Resources.Load<Shader>("Freeman/GyroWave"));
        readonly MeshRenderer[] layers = new MeshRenderer[3];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public static Vector2 Source(int i) => new Vector2(-252+(i-1)*97,82+(i-1)*6);
        public static float Contact(int i) => .64f+RankImpact.Delay(i);
        public static float Power(int i) => i==0 ? .36f : i==1 ? .54f : .98f;
        // X/Y use panel units and Z is roll in degrees. A strike left of centre
        // pushes the left edge down first. Sample from rest even when scrubbing.
        static Vector3 Impulse(float age)
        {
            float t=age*PlaybackSpeed;
            if (t<=0 || t>=.60f) return Vector3.zero;
            float envelope=Exp(-7.4f*t)*SmoothStep(0,1,(.60f-t)/.12f);
            return envelope*new Vector3(-8*Sin(33*t),-25*Sin(41*t),1.16f*Sin(35*t));
        }

        public static Vector3 Recoil(float elapsed, bool perfect)
        {
            if (perfect) return Impulse(elapsed-GyroMotion.Contact);
            Vector3 total=Vector3.zero;
            for (int i=0;i<3;i++) total+=Power(i)*Impulse(elapsed-Contact(i));
            return total*.54f;
        }

        // Invert the rendered ring radius so each piece moves when the front reaches it.
        public static float Arrival(float distance) =>
            (1-Sqrt(1-Clamp01(distance/Range)))*Travel/PlaybackSpeed;

        public static Vector4 Pulse(Vector2 source, float age)
        {
            float u=Clamp01(age/Travel);
            return new Vector4(source.x,source.y,Range*u*(2-u),age);
        }

        public ResultWave(Transform panel)
        {
            for (int i=0;i<3;i++)
            {
                var layer=RhythmStage.MakePrimitive("Letter wave "+i,PrimitiveType.Quad,material,panel);
                layer.localScale=new Vector3(1000,720,1);
                layer.localPosition=Vector3.back;
                layers[i]=layer.GetComponent<MeshRenderer>();
                layers[i].sortingOrder=11;
            }
        }

        public void Show(float t)
        {
            for (int i=0;i<3;i++)
            {
                float age=(t-Contact(i))*PlaybackSpeed;
                layers[i].enabled=age>=0 && age<Travel;
                if (!layers[i].enabled) continue;
                Vector3 rgb=RankImpact.At("SSS",i,t).Tint;
                block.SetVector("_Letter",new Vector4(rgb.x,rgb.y,rgb.z,Power(i)));
                block.SetVector("_Pulse",Pulse(Source(i),age));
                layers[i].SetPropertyBlock(block);
            }
        }

        public void Hide() { foreach (var layer in layers) layer.enabled=false; }
        public void Dispose() => Object.Destroy(material);
    }
}
