using System;
// Small managed substitutes for Unity's float math and attributes. No Unity runtime.
namespace UnityEngine.Rendering { public enum IndexFormat {} }
namespace UnityEngine {
    public static class Debug { public static void LogError(object o) {
        if(TestTools.LogAssert.Expected?.IsMatch(o.ToString())==true)TestTools.LogAssert.Expected=null;
        else Console.Error.WriteLine(o);
    } }
    public static class Application {public const string unityVersion="standalone"; public const int platform=-1;}
    public class MinAttribute : Attribute { public MinAttribute(float x) {} }
    public class RangeAttribute : Attribute { public RangeAttribute(float a,float b) {} }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 forward=>new(0,0,1);
        public static Vector3 down=>new(0,-1,0);
        public static Vector3 left=>new(-1,0,0);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Mathf.Clamp01(t);
        public static Vector3 operator -(Vector3 a)=>a*(-1);
        public static Vector3 up=>new(0,1,0);
        public static Vector3 right=>new(1,0,0);
        public static Vector3 zero=>new(0,0,0);
        public float sqrMagnitude=>Dot(this,this);
        public void Normalize()=>this=normalized;
        public float magnitude=>Mathf.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude>1e-5f?this/magnitude:zero;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
        public static Vector3 operator /(Vector3 a,float k)=>new(a.x/k,a.y/k,a.z/k);
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
    }
    public static class Mathf {
        public const float PI=(float)Math.PI, Deg2Rad=PI/180, Rad2Deg=1/Deg2Rad;
        public static float Clamp01(float x)=>Clamp(x,0,1);
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static float Min(float a,float b,float c)=>Math.Min(Math.Min(a,b),c);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Abs(float x)=>Math.Abs(x);
        public static float Sqrt(float x)=>(float)Math.Sqrt(x);
        public static float Pow(float x,float y)=>(float)Math.Pow(x,y);
        public static float Floor(float x)=>(float)Math.Floor(x);
        public static int FloorToInt(float x)=>(int)Math.Floor(x);
        public static float Sin(float a)=>(float)Math.Sin(a);
        public static float Cos(float a)=>(float)Math.Cos(a);
        public static int CeilToInt(float a)=>(int)Math.Ceiling(a);
        public static int RoundToInt(float a)=>(int)Math.Round(a);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        public static float Acos(float x)=>(float)Math.Acos(x);
        public static float Atan2(float a,float b)=>(float)Math.Atan2(a,b);
        public static float Sign(float x)=>x>=0?1:-1;
        public static float SmoothStep(float a,float b,float t) {
            t=Clamp01(t); t=-2*t*t*t+3*t*t; return b*t+a*(1-t);
        }
    }
}
namespace UnityEngine {
    public enum LogType {Error}
}
namespace UnityEngine.TestTools {
    public static class LogAssert {
        public static System.Text.RegularExpressions.Regex Expected;
        public static void Expect(LogType type,System.Text.RegularExpressions.Regex pattern)=>Expected=pattern;
    }
}
namespace UnityEngine {
    public record struct Color(float r,float g,float b,float a=1) {
        public static Color red=>new(1,0,0);
        public static Color cyan=>new(0,1,1);
        public static Color yellow=>new(1,1,0);
        public static Color Lerp(Color u,Color v,float t)=>new(Mathf.Lerp(u.r,v.r,t),Mathf.Lerp(u.g,v.g,t),
            Mathf.Lerp(u.b,v.b,t),Mathf.Lerp(u.a,v.a,t));
    }
}
