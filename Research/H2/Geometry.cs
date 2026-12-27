using System;
using System.Collections.Generic;
namespace UnityEngine {
    public static partial class Debug {
        public static void Log(object value,object context){}
        public static void LogWarning(object value,object context)=>Console.Error.WriteLine(value);
    }
    public partial record struct Color {
        public static Color operator +(Color a,Color b)=>new(a.r+b.r,a.g+b.g,a.b+b.b,a.a+b.a);
        public static Color operator *(Color a,float k)=>new(a.r*k,a.g*k,a.b*k,a.a*k);
    }
    public record struct Vector2(float x,float y) {
        public static Vector2 up=>new(0,1);
        public static Vector2 Min(Vector2 a,Vector2 b)=>new(Math.Min(a.x,b.x),Math.Min(a.y,b.y));
        public static Vector2 Max(Vector2 a,Vector2 b)=>new(Math.Max(a.x,b.x),Math.Max(a.y,b.y));
        public static Vector2 operator *(float k,Vector2 a)=>a*k;
        public static Vector2 zero=>default;
        public float sqrMagnitude=>x*x+y*y;
        public float magnitude=>Mathf.Sqrt(sqrMagnitude);
        public Vector2 normalized=>magnitude>1e-5f?this/magnitude:zero;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator -(Vector2 a)=>new(-a.x,-a.y);
        public static Vector2 operator *(Vector2 a,float k)=>new(a.x*k,a.y*k);
        public static Vector2 operator /(Vector2 a,float k)=>new(a.x/k,a.y/k);
        public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
        public static Vector2 LerpUnclamped(Vector2 a,Vector2 b,float t)=>a+(b-a)*t;
        public static Vector2 Lerp(Vector2 a,Vector2 b,float t)=>LerpUnclamped(a,b,Mathf.Clamp01(t));
        public static float Distance(Vector2 a,Vector2 b)=>(a-b).magnitude;
    }
    public class Mesh {
        public string name;
        public Rendering.IndexFormat indexFormat;
        Vector3[] data;
        public Vector3[] vertices {get=>(Vector3[])data.Clone(); set=>data=value;}
        public int[] triangles;
        public Vector3[] normals=[];
        public Color[] colors=[];
        public Vector2[] uv=[];
        public void SetVertices(List<Vector3> v)=>data=v.ToArray();
        public void SetTriangles(List<int> t,int sub)=>triangles=t.ToArray();
        public void SetNormals(List<Vector3> n)=>normals=n.ToArray();
        public void SetColors(List<Color> c)=>colors=c.ToArray();
        public void SetUVs(int idx,List<Vector2> u)=>uv=u.ToArray();
        public void RecalculateNormals(){}
        public void RecalculateBounds(){}
        public Mesh Copy()=>(Mesh)MemberwiseClone();
    }
}
namespace UnityEngine {
    public partial struct Vector3 {
        public static bool operator ==(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<1e-10f;
        public static bool operator !=(Vector3 a,Vector3 b)=>!(a==b);
        public override bool Equals(object obj)=>obj is Vector3 v && x==v.x&&y==v.y&&z==v.z;
        public override int GetHashCode()=>HashCode.Combine(x,y,z);
    }
}
