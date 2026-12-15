// 只在 .NET 测试里提供 Unity 数学类型。碰撞和路径代码直接编译自客户端。
using System;
namespace UnityEngine
{
    public readonly struct Vector2
    {
        public readonly float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static float Distance(Vector2 a, Vector2 b) =>
            MathF.Sqrt((b.x-a.x)*(b.x-a.x) + (b.y-a.y)*(b.y-a.y));
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) =>
            new Vector2(a.x + (b.x-a.x)*t, a.y + (b.y-a.y)*t);
    }
    static class Mathf
    {
        public const float PI = MathF.PI;
        public static float Cos(float x) => MathF.Cos(x);
        public static float Sin(float x) => MathF.Sin(x);
        public static float Sqrt(float x) => MathF.Sqrt(x);
        public static int Abs(int x) => Math.Abs(x);
        public static int Min(int x, int y) => Math.Min(x, y);
        public static int Max(int x, int y) => Math.Max(x, y);
        public static int FloorToInt(float x) => (int)MathF.Floor(x);
        public static int CeilToInt(float x) => (int)MathF.Ceiling(x);
    }
}
