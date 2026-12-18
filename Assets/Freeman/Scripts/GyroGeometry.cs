using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Freeman
{
    // Profiles in the original IcePreview gyro coordinate system. The assembly
    // maps each joint onto the corresponding Unity axis at construction time.
    internal static class GyroGeometry
    {
        // Cross-sections are radius, axial position, diffuse level, inlay and polish.
        // Each bevel meets its neighbours with a hard normal, smooth around the perimeter.
        readonly struct Cut
        {
            public readonly float r,z;
            public readonly Color finish;
            public Cut(float radius, float depth, float light=0, float ink=0, float polish=.48f)
            {
                r=radius;
                z=depth;
                finish=new Color(light,ink,polish,0);
            }
        }

        static Mesh Lathe(string name, int steps, Cut[] profile, float arc=2*PI)
        {
            int count=2*(steps+1)*(profile.Length-1);
            var points=new List<Vector3>(count);
            var normals=new List<Vector3>(count);
            var colors=new List<Color>(count);
            var triangles=new List<int>(6*steps*(profile.Length-1));
            for (int i=0;i+1<profile.Length;i++)
            {
                var a=profile[i]; var b=profile[i+1];
                for (int j=0;j<=steps;j++)
                {
                    float phi=arc*j/steps, x=Cos(phi), y=Sin(phi);
                    var normal=new Vector3((a.z-b.z)*x,(a.z-b.z)*y,b.r-a.r).normalized;
                    int k=points.Count;
                    points.Add(new Vector3(a.r*x,a.r*y,a.z));
                    points.Add(new Vector3(b.r*x,b.r*y,b.z));
                    normals.Add(normal); normals.Add(normal);
                    colors.Add(a.finish); colors.Add(a.finish);
                    if (j==steps) continue;
                    triangles.Add(k); triangles.Add(k+2); triangles.Add(k+1);
                    triangles.Add(k+1); triangles.Add(k+2); triangles.Add(k+3);
                }
            }
            var mesh=new Mesh { name=name };
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            return mesh;
        }

        public static Mesh Gimbal(float r, float h, float d) => Lathe("Bevelled gimbal",128,new Cut[]
        {
            new(r + h - .021f, -d, .26f, .16f),
            new(r + h, -d + .019f, .025f, 0, .42f),
            new(r + h, -.018f, .28f, .48f),
            new(r + h, -.006f, .011f, 0, .7f),
            new(r + h, d - .017f, .32f, .36f),
            new(r + h - .019f, d, .23f, .94f),
            new(r + h - .026f, d, .096f, .13f),
            new(r + h - .037f, d - .009f, .015f, 0, .23f),
            new(r - h + .034f, d - .009f, .065f, .17f),
            new(r - h + .026f, d, .16f, .5f),
            new(r - h + .016f, d, .38f, .19f),
            new(r - h, d - .017f, .017f, 0, .76f),
            new(r - h, -d + .015f, .12f, .18f),
            new(r - h + .018f, -d, .022f, 0, .35f),
            new(r + h - .03f, -d, .16f, .57f),
            new(r + h - .021f, -d),
        });

        public static Mesh Bearing() => Lathe("Bearing",48,new Cut[]
        {
            new(.057f, -.175f, .038f, 0, .84f),
            new(.057f, -.149f, .15f, .52f),
            new(.057f, -.141f, .012f, 0, 1.12f),
            new(.057f, -.056f, .22f, .05f),
            new(.1f, -.056f, .18f),
            new(.126f, -.025f, .047f, 0, .85f),
            new(.126f, -.018f, .145f, .61f),
            new(.126f, -.012f, .029f, 0, .75f),
            new(.126f, .026f, .2f, .65f),
            new(.112f, .044f, .2f),
            new(.094f, .05f, .032f),
            new(.075f, .05f, .35f, .62f),
            new(.064f, .05f, .055f),
            new(.048f, .037f, .18f, .25f),
            new(.031f, .044f, .3f, .83f),
            new(.0001f, .053f),
        });

        public static Mesh Tip() => Lathe("Tip",36,new Cut[]
        {
            new(.064f, 2.32f, .1f, 0),
            new(.103f, 2.406f, .24f, .38f),
            new(.151f, 2.45f, .19f, .02f),
            new(.151f, 2.494f, .33f, .81f),
            new(.142f, 2.511f, .12f, .15f),
            new(.112f, 2.535f, .07f, .03f, .94f),
            new(.048f, 2.682f, .37f, .67f),
            new(.038f, 2.699f, .34f, .2f),
            new(.012f, 2.748f, .5f, 1.08f),
            new(.0001f, 2.76f),
        });

        public static Mesh Axle() => Lathe("Axle",48,new Cut[]
        {
            new(.21f, -.018f, .025f),
            new(.21f, .095f, .29f),
            new(.177f, .134f, .14f, .48f),
            new(.152f, .134f, .056f),
            new(.11f, .134f, .26f, .27f),
            new(.09f, .176f, .03f),
            new(.09f, .206f, .15f, .92f),
            new(.09f, .226f, .045f),
            new(.043f, .318f, .034f, .025f, 1.3f),
            new(.043f, 1.285f, .042f),
            new(.095f, 1.36f, .21f, .41f),
            new(.095f, 1.397f, .06f),
            new(.125f, 1.436f, .023f, .0f, .81f),
            new(.125f, 1.571f, .33f, .05f),
            new(.098f, 1.603f, .22f, .85f),
            new(.075f, 1.603f, .054f),
            new(.065f, 1.646f, .43f, .24f),
            new(.043f, 1.674f, .48f, 1.09f),
            new(.0001f, 1.724f),
        });

        public static Mesh Index() => Lathe("Spin index",8,new Cut[]
        {
            new(1.175f, -.079f, .18f, .9f),
            new(1.175f, .067f, .22f, .86f),
            new(1.12f, .151f, .16f, .66f),
            new(1.08f, .18f, .16f, .86f),
            new(1.034f, .162f, .18f, .94f),
            new(.95f, .162f),
        },arc:.035f);

        // Separate face vertices preserve the narrow, planar highlights as the wheel turns.
        sealed class Facets
        {
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Color> shades = new List<Color>();

            public void Triangle(Vector3 a,Vector3 b,Vector3 c,Color ca,Color cb,Color cc)
            {
                points.Add(a); points.Add(b); points.Add(c);
                shades.Add(ca); shades.Add(cb); shades.Add(cc);
            }

            public void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color start,Color end)
            {
                Triangle(a,b,c,start,start,end);
                Triangle(c,d,a,end,end,start);
            }

            public Mesh Build(string name)
            {
                var mesh=new Mesh {name=name};
                var indices=new int[points.Count];
                for(int i=0;i<indices.Length;i++) indices[i]=i;
                mesh.SetVertices(points);
                mesh.SetColors(shades);
                mesh.SetTriangles(indices,0);
                mesh.RecalculateNormals();
                return mesh;
            }
        }

        // Local Y is reflected across the spindle when converting the swept profile to Unity.
        static Vector3 Polar(float radius,float angle,float z) =>
            new Vector3(radius*Cos(angle),-radius*Sin(angle),z);

        public static Mesh Spoke()
        {
            var sections=new (float radius,float turn,float width,float depth)[]
            {
                (.18f,-.30f,.42f,.073f), (.34f,-.24f,.29f,.065f),
                (.65f,-.025f,.14f,.046f), (.84f,.094f,.106f,.042f)
            };
            Vector3 Point(int i, float side, float h)
            {
                var s=sections[i];
                return Polar(s.radius,s.turn+side*s.width,h*s.depth);
            }

            var blade=new Facets();
            for(int i=0;i<sections.Length-1;i++)
            for(int h=-1;h<=1;h+=2)
            {
                void Strip(float a,float b,Color finish) =>
                    blade.Face(Point(i,a,h),Point(i+1,a,h),Point(i+1,b,h),Point(i,b,h),finish,finish);
                Strip(-1,-.73f,new Color(.16f,.41f,.65f,0));
                Strip(-.73f,.65f,new Color(.032f,0,.28f,0));
                Strip(.65f,1,new Color(.23f,.16f,.72f,0));
                var wall=new Color(.026f,0,.35f,0);
                blade.Face(Point(i,h,-1),Point(i+1,h,-1),Point(i+1,h,1),Point(i,h,1),wall,wall);
            }
            return blade.Build("Swept spoke");
        }

        static Color Linear(int rgb) =>
            ((Color)new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255)).linear;

        static readonly Color[] Gold =
        {
            Linear(0x341602), Linear(0xa65104), Linear(0xdd7f07), Linear(0xffa811),
            Linear(0xffcb2b), Linear(0xffe463), Linear(0xfff49b)
        };

        static Color Tone(float level)
        {
            int i=Clamp(FloorToInt(level),0,5);
            return Color.Lerp(Gold[i],Gold[i+1],level-i);
        }

        public static void GlassPalette(Material m, bool gold)
        {
            Color At(int i,int blue) => gold ? Gold[i] : Linear(blue);
            m.SetVector("_Recess",At(0,0x010820));
            m.SetVector("_Body",At(3,0x05acff));
            m.SetVector("_Bevel",At(4,0x33dcff));
            m.SetVector("_Reflection",At(5,0x9ff6ff));
            m.SetVector("_Pearl",Color.Lerp(At(5,0x9ff6ff),At(6,0xf6ffff),.5f));
        }

        // The trophy needs the back, sides and inlays of the original Pure Tap.
        // Its centre is occupied by the moving spindle, not the gameplay hit marker.
        const int Segments=96;
        const float Step=2*PI/Segments;

        public static Mesh TapRim()
        {
            var rim=new Facets();
            uint seed=17;
            float Noise() => (seed=unchecked(seed*1664525+1013904223))/4294967296f;
            static Vector3 Point(float inset,float angle,float z) =>
                Polar(1-inset,angle,.11f+1.45f*(z-.11f));

            void CutGlass(float a,float b,float za,float zb,float light,float noise,float detail)
            {
                float grain=(a>=.078f && b<=.248f && za>0 && zb>0) ? .14f : 1;
                for(int i=0;i<Segments;i++)
                {
                    float s=i*Step;
                    float intensity=light+noise*grain*(.56f*Sin(3*s+.6f)+.17f*Cos(10*s-1)+.66f*(Noise()-.48f));
                    float lo=intensity+(Noise()-.5f)*grain*detail, hi=intensity+(Noise()-.5f)*grain*detail;
                    float slope=noise*.28f;
                    var p=Point(a,s,za); var q=Point(a,s+Step,za);
                    var r=Point(b,s+Step,zb); var t=Point(b,s,zb);
                    rim.Triangle(p,q,r,Tone(lo+slope),Tone(lo+slope),Tone(lo-slope));
                    rim.Triangle(r,t,p,Tone(hi-slope),Tone(hi-slope),Tone(hi+slope));
                }
            }
            CutGlass(.075f,0,-.145f,-.083f,2.75f,1.1f,.7f);
            CutGlass(0,0,-.083f,.035f,1.4f,1.25f,1.4f);
            CutGlass(0,.048f,.035f,.09f,3.6f,1.25f,1.2f);
            CutGlass(.048f,.078f,.09f,.108f,4.7f,.6f,.4f);
            CutGlass(.078f,.113f,.108f,.096f,2.5f,.84f,1.2f);
            CutGlass(.113f,.205f,.096f,.096f,.98f,.76f,.62f);
            CutGlass(.205f,.248f,.096f,.11f,2.8f,1.1f,1);
            CutGlass(.248f,.291f,.11f,.06f,3.5f,1.35f,1.5f);
            CutGlass(.291f,.291f,.06f,-.08f,1.5f,.9f,1.35f);
            CutGlass(.291f,.236f,-.08f,-.145f,3,1.4f,1);
            CutGlass(.236f,.075f,-.145f,-.145f,1.7f,.97f,.7f);

            // Vertex alpha selects the surface response in GyroGlass.
            // 0 = suspension, 1 = cut glass, 2 = polished inlay, 3 = smoked lens.
            var amber=new Color(1.20f,.34f,.006f,2);
            var champagne=new Color(2.55f,1.49f,.24f,2);
            var pearl=new Color(3.1f,2.08f,.68f,2);
            void Inlay(float a,float b,float za,float zb,Color ca,Color cb)
            {
                for(int i=0;i<Segments;i++)
                {
                    float s=i*Step;
                    rim.Face(Point(a,s,za),Point(a,s+Step,za),Point(b,s+Step,zb),Point(b,s,zb),ca,cb);
                }
            }
            Inlay(.022f,.04f,.063f,.085f,amber,champagne);
            Inlay(.041f,.052f,.086f,.098f,champagne,amber);
            Inlay(.058f,.066f,.101f,.108f,pearl,pearl);
            Inlay(.24f,.256f,.111f,.109f,amber,champagne);
            Inlay(.282f,.29f,.08f,.066f,pearl,pearl);
            Inlay(.2915f,.2915f,-.066f,-.051f,pearl,pearl);
            Inlay(-.001f,-.001f,-.08f,-.053f,amber,champagne);
            Inlay(.073f,.094f,-.147f,-.147f,amber,champagne);
            Inlay(.219f,.234f,-.147f,-.147f,amber,champagne);
            for(int i=0;i<Segments;i+=2)
            {
                float angle=i*Step;
                bool major=i%24==0;
                float w=major?.015f:.0035f, r=major?.635f:i%6==0?.65f:.674f;
                var c=Tone(major?5.1f:i%6==0?3.1f:2);
                c.a=2;
                rim.Face(Polar(r,angle-w,.062f),Polar(r,angle+w,.062f),
                    Polar(.692f,angle+w,.062f),Polar(.692f,angle-w,.062f),c,c);
            }
            return rim.Build("Gold Tap");
        }

        public static Mesh Lens()
        {
            var lens=new Facets();
            var edge=Tone(.84f); var centre=Tone(.23f);
            edge.a=centre.a=3;
            for(int i=0;i<Segments;i++)
                lens.Triangle(Polar(.711f,i*Step,.005f),Polar(.711f,(i+1)*Step,.005f),
                    Vector3.back*.012f,edge,edge,centre);
            return lens.Build("Frozen lens");
        }
    }
}
