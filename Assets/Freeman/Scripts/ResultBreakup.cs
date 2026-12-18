using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

namespace Freeman
{
    // Keep layout and hit targets intact. Every frame starts with the original Canvas mesh,
    // so a seek, a dropped frame or an interrupted replay cannot accumulate errors.
    [DisallowMultipleComponent]
    internal sealed class ResultBreakup : BaseMeshEffect
    {
        enum Kind { Label, Song, Jacket, Score, Count, Row, Rule, Accent }
        const float Duration = 1.55f;
        Kind kind;
        Vector2 strike;
        float elapsed = -1;

        public static ResultBreakup[] Attach(Transform panel, Vector2 origin)
        {
            var effects = new List<ResultBreakup>();
            foreach (var item in panel.GetComponentsInChildren<Graphic>(true))
            {
                // The retry button is drawn into the backing. Its label stays with the rim.
                if (item.transform.parent!=panel || item.name=="Background" || item.name=="Result actions") continue;
                var fx=item.gameObject.AddComponent<ResultBreakup>();
                fx.strike=origin;
                var digits=item.GetComponent<ResultDigits>();
                if (digits) fx.kind=digits.Score ? Kind.Score : Kind.Count;
                else if (item.name=="Song and difficulty" || item.name=="Chart info") fx.kind=Kind.Song;
                else if (item is RawImage) fx.kind=Kind.Jacket;
                else if (item is Image)
                {
                    var rect=item.rectTransform.rect;
                    if (rect.width>200) fx.kind=rect.height<3 ? Kind.Rule : Kind.Row;
                    else if (rect.height>=40) fx.kind=Kind.Accent;
                }
                effects.Add(fx);
            }
            return effects.ToArray();
        }

        public void Sample(float seconds)
        {
            // The farthest point on this canvas is less than 900 units from the strike.
            float next=seconds>0 && seconds<Duration+ResultWave.Arrival(900) ? seconds : -1;
            if (elapsed==next) return;
            elapsed=next;
            graphic.SetVerticesDirty();
        }

        // Critically damped return from the peak, with zero initial velocity.
        // Only the subpixel tail needs a smooth cutoff before mesh updates stop.
        static float Settle(float time, float peak)
        {
            float x=7.5f*Max(0,time-peak);
            return (1+x)*Exp(-x)*SmoothStep(0,1,(Duration-time)/.22f);
        }

        // A short throw away from the impact gives way to gravity and a damped swing
        // about an upper fastener. Each digit has its own period, tilt and hanging height.
        Matrix4x4 Pose(Vector3 centre, float height, int index, int glyphs=1)
        {
            Vector2 point=graphic.rectTransform.anchoredPosition+(Vector2)centre;
            Vector2 radial=point-strike;
            float age=elapsed-ResultWave.Arrival(radial.magnitude);
            if (age<=0 || age>=Duration) return Matrix4x4.identity;
            Vector2 dir=radial.normalized;
            float seed=point.x*.034f+point.y*.049f+index*1.71f;
            float variation=Sin(seed);
            float sign=Cos(seed*1.27f)<0 ? -1 : 1;
            bool score=kind==Kind.Score, numeric=score || kind==Kind.Count;
            bool strip=kind==Kind.Rule || kind==Kind.Row || kind==Kind.Accent;
            // The large, tightly tracked score swings on alternating corners.
            if (score) sign=(index&1)==0 ? -1 : 1;
            float span=.28f+.035f*variation;
            float throwUp=Sin(PI*Clamp01(age/span));
            float hang=SmoothStep(0,1,(age-.10f)/.26f);
            float sway=Sin((13.5f+2.8f*variation)*age)*Exp(-1.25f*age);
            float recovery=Settle(age,.36f);
            float loose=SmoothStep(0,1,age/.115f)*recovery;
            float cant=sign*(.39f*hang+.92f*sway)*recovery;
            float amplitude=score ? 1 : kind==Kind.Count ? Min(.47f,height*.017f+.045f) : kind==Kind.Jacket ? .65f : .40f;
            Vector3 shift;
            float roll, pitch, yaw, width=1;
            if (strip)
            {
                float power=kind==Kind.Rule ? 1.35f : 1;
                width=1-.083f*loose;
                shift=new Vector3(10*dir.x*throwUp+3*sign*loose,
                    10*dir.y*throwUp+power*(9*cant-4*hang*recovery),-5*throwUp);
                roll=power*(5.6f*cant+sign*2.5f*throwUp);
                pitch=0;
                yaw=0;
            }
            else
            {
                float drop=(score ? 12+9*variation : 15+10*variation)*hang*recovery;
                float lift=(18+14*variation)*throwUp;
                shift=amplitude*new Vector3(
                    dir.x*17*throwUp+sign*2*sway*recovery,
                    dir.y*21*throwUp+lift-drop+8*sway*recovery,-26*throwUp-7*loose);
                roll=(numeric ? 23 : 6)*cant+sign*3*throwUp;
                if (score)
                {
                    // Let the wave lift digits in turn. Spread the row together once
                    // the wave has cleared it so one zero cannot run into the next.
                    float open=SmoothStep(0,1,(elapsed-.27f)/.15f)*Settle(elapsed,.42f);
                    shift.x=(19+index*8.6f)*open;
                    shift.z*=.42f;
                    width=1-.09f*loose;
                    roll*=.50f+.50f*open;
                }
                else if (numeric)
                {
                    shift.x+=(index-(glyphs-1)*.5f)*Min(12,height*.38f)*loose;
                    width=1-.06f*loose;
                }
                pitch=amplitude*15*throwUp;
                yaw=amplitude*sign*(20*throwUp+10*sway*recovery);
            }
            var pivot=centre+Vector3.up*(numeric ? height*.17f : 0);
            return Matrix4x4.TRS(pivot+shift,Quaternion.Euler(pitch,yaw,roll),new Vector3(width,1,1))
                 * Matrix4x4.Translate(-pivot);
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || elapsed<0 || mesh.currentVertCount<4) return;
            if (kind==Kind.Row || kind==Kind.Rule)
            {
                SplitStrip(mesh);
                return;
            }
            bool single=kind!=Kind.Score && kind!=Kind.Count;
            int length=single ? mesh.currentVertCount : 4;
            UIVertex v=default;
            for (int start=0;start+length<=mesh.currentVertCount;start+=length)
            {
                mesh.PopulateUIVertex(ref v,start);
                var bounds=new Bounds(v.position,Vector3.zero);
                for (int i=1;i<length;i++)
                {
                    mesh.PopulateUIVertex(ref v,start+i);
                    bounds.Encapsulate(v.position);
                }
                var centre=bounds.center;
                // Use one hinge for the song and its subtitle, and one for each row's first tile and stripe.
                if (kind==Kind.Song) centre=new Vector2(-220,239)-graphic.rectTransform.anchoredPosition;
                if (kind==Kind.Accent) centre.x=-337.5f-graphic.rectTransform.anchoredPosition.x;
                var pose=Pose(centre,bounds.size.y,start/4,mesh.currentVertCount/4);
                for (int i=start;i<start+length;i++)
                {
                    mesh.PopulateUIVertex(ref v,i);
                    v.position=pose.MultiplyPoint3x4(v.position);
                    mesh.SetUIVertex(v,i);
                }
            }
        }

        // Flat, untextured UI bars. Cut the row at column boundaries and each rule into
        // shorter strips. No extra GameObjects or per-frame arrays are needed.
        void SplitStrip(VertexHelper mesh)
        {
            var rect=graphic.rectTransform.rect;
            int count=kind==Kind.Row ? 4 : 8;
            float width=rect.width/count;
            UIVertex v=default;
            mesh.PopulateUIVertex(ref v,0);
            mesh.Clear();
            for (int i=0;i<count;i++)
            {
                float x=rect.xMin+i*width;
                var pose=Pose(new Vector3(x+width*.5f,rect.center.y,0),rect.height,i);
                int j=i*4;
                for (int k=0;k<4;k++)
                {
                    var corner=new Vector3(k<2 ? x : x+width,k==0 || k==3 ? rect.yMin : rect.yMax,0);
                    v.position=pose.MultiplyPoint3x4(corner);
                    mesh.AddVert(v);
                }
                mesh.AddTriangle(j,j+1,j+2);
                mesh.AddTriangle(j+2,j+3,j);
            }
        }
    }
}
