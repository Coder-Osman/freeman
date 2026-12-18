using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

namespace Freeman
{
    // Move the original UI.Text quads. Their content, layout and hit data stay untouched.
    // Coupling the horizontal push preserves legibility while the wave lifts each glyph.
    [DisallowMultipleComponent]
    internal sealed class ResultDigits : BaseMeshEffect
    {
        Vector2 origin;
        float elapsed;
        bool perfect;
        bool active;
        float weight;
        bool score;

        public void Configure(bool main, float strength)
        {
            score=main;
            weight=strength;
        }

        public void Sample(float t, bool ground, Vector2 epicentre)
        {
            bool moving=ground ? t>=0 && t<.85f : t>=.64f && t<2.1f;
            if (!active && !moving) return;
            active=moving;
            perfect=ground;
            origin=epicentre;
            elapsed=t;
            graphic.SetVerticesDirty();
        }

        // Compute the phase from the projected resting position, never from last frame's displacement.
        Vector3 Kick(Vector2 point)
        {
            if (!active) return Vector3.zero;
            Vector3 force=Vector3.zero;
            for (int i=0;i<(perfect?1:3);i++)
            {
                var source=perfect ? origin : ResultWave.Source(i);
                float d=(point-source).magnitude;
                float age=elapsed-(perfect ? 0 : ResultWave.Contact(i))-ResultWave.Delay(d);
                if (age<=0 || age>=.42f) continue;
                float power=perfect ? 1.22f : ResultWave.Power(i);
                float impulse=1.53f*Exp(-10.8f*age)*Sin(41*age)*Clamp01((.42f-age)/.08f);
                var dir=(point-source)/Max(1,d);
                force+=new Vector3(dir.x,dir.y,1)*(weight*power*impulse/(1+.00073f*d));
            }
            return force;
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount<4) return;
            var rect=graphic.rectTransform;
            int n=mesh.currentVertCount/4;
            var label=(Text)graphic;
            bool percent=score && label.text.EndsWith("%");
            UIVertex a=default, b=default, v=default;
            mesh.PopulateUIVertex(ref a,0);
            mesh.PopulateUIVertex(ref b,2);
            float baseline=Min(a.position.y,b.position.y);
            Vector2 halfTexel=label.mainTexture.texelSize*.5f;
            Vector2 start=rect.anchoredPosition;
            var common=Kick(start);
            float groupX=score ? 20*common.x : 0;
            for (int k=0;k<n;k++)
            {
                mesh.PopulateUIVertex(ref a,4*k);
                mesh.PopulateUIVertex(ref b,4*k+2);
                Vector3 centre=(a.position+b.position)*.5f;
                bool suffix=percent && k==n-1;
                float size=suffix ? .53f : 1;
                float tracking=score ? -2.6f*k : 0;
                float width=Abs(a.position.x-b.position.x);
                Vector3 anchor=centre;
                anchor.x+=tracking+(suffix?6-width*(1-size)*.5f:0);
                if (suffix) anchor.y=baseline+(centre.y-baseline)*size;
                var f=Kick(start+(Vector2)anchor);
                float dx=score ? groupX+4.5f*f.x : 27*f.x;
                float dy=score ? 25*(.75f*f.y+.75f*f.z) : 26*f.y;
                var rotation=Quaternion.AngleAxis(-5.3f*(f.x+.34f*f.y),Vector3.forward);
                var scale=new Vector3(1+(score?-.04f:.09f)*f.z,1+.148f*f.z,1)*size;
                for (int corner=0;corner<4;corner++)
                {
                    int j=4*k+corner;
                    mesh.PopulateUIVertex(ref v,j);
                    // Clamp bilinear footprints to this digit in the dynamic atlas.
                    // Otherwise a neighbouring glyph can leave a hairline on a moving edge.
                    var uvMid=(a.uv0+b.uv0)*.5f;
                    v.uv0.x=MoveTowards(v.uv0.x,uvMid.x,halfTexel.x);
                    v.uv0.y=MoveTowards(v.uv0.y,uvMid.y,halfTexel.y);
                    v.position=anchor+new Vector3(dx,dy,0)+rotation*Vector3.Scale(v.position-centre,scale);
                    if (suffix) v.color=new Color32(207,233,255,255);
                    mesh.SetUIVertex(v,j);
                }
            }
        }
    }

    // One analytic front shared by the light and the individual digit impulses.
    internal sealed class ResultWave : System.IDisposable
    {
        const float Range = 1160, Travel = .48f;
        readonly Material material = new Material(Resources.Load<Shader>("Freeman/GyroWave"));
        readonly MeshRenderer[] layers = new MeshRenderer[3];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public static Vector2 Source(int i) => new Vector2(-252+(i-1)*97,82+(i-1)*6);
        public static float Contact(int i) => .64f+RankImpact.Delay(i);
        public static float Power(int i) => i==0 ? .36f : i==1 ? .54f : .98f;
        public static float Delay(float d) => Travel*(1-Sqrt(1-Clamp01(d/Range)));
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
                float age=t-Contact(i);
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
