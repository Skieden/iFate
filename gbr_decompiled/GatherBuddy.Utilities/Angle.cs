using System;
using System.Numerics;

namespace GatherBuddy.Utilities;

public struct Angle
{
	public float Rad;

	public const float RadToDeg = 180f / (float)Math.PI;

	public const float DegToRad = (float)Math.PI / 180f;

	public const float HalfPi = (float)Math.PI / 2f;

	public const float DoublePI = (float)Math.PI * 2f;

	public readonly float Deg => Rad * (180f / (float)Math.PI);

	public Angle(float radians = 0f)
	{
		Rad = radians;
	}

	public static Angle FromDirection(Vector2 dir)
	{
		return new Angle(MathF.Atan2(dir.X, dir.Y));
	}

	public static Angle FromDirectionXZ(Vector3 dir)
	{
		return new Angle(MathF.Atan2(dir.X, dir.Z));
	}

	public readonly Vector2 ToDirection()
	{
		return new Vector2(Sin(), Cos());
	}

	public readonly Vector3 ToDirectionXZ()
	{
		return new Vector3(Sin(), 0f, Cos());
	}

	public static bool operator ==(Angle l, Angle r)
	{
		return l.Rad == r.Rad;
	}

	public static bool operator !=(Angle l, Angle r)
	{
		return l.Rad != r.Rad;
	}

	public static Angle operator +(Angle a, Angle b)
	{
		return new Angle(a.Rad + b.Rad);
	}

	public static Angle operator -(Angle a, Angle b)
	{
		return new Angle(a.Rad - b.Rad);
	}

	public static Angle operator -(Angle a)
	{
		return new Angle(0f - a.Rad);
	}

	public static Angle operator *(Angle a, float b)
	{
		return new Angle(a.Rad * b);
	}

	public static Angle operator *(float a, Angle b)
	{
		return new Angle(a * b.Rad);
	}

	public static Angle operator /(Angle a, float b)
	{
		return new Angle(a.Rad / b);
	}

	public static bool operator >(Angle a, Angle b)
	{
		return a.Rad > b.Rad;
	}

	public static bool operator <(Angle a, Angle b)
	{
		return a.Rad < b.Rad;
	}

	public static bool operator >=(Angle a, Angle b)
	{
		return a.Rad >= b.Rad;
	}

	public static bool operator <=(Angle a, Angle b)
	{
		return a.Rad <= b.Rad;
	}

	public readonly Angle Abs()
	{
		return new Angle(Math.Abs(Rad));
	}

	public readonly float Sin()
	{
		return MathF.Sin(Rad);
	}

	public readonly float Cos()
	{
		return MathF.Cos(Rad);
	}

	public readonly float Tan()
	{
		return MathF.Tan(Rad);
	}

	public static Angle Asin(float x)
	{
		return new Angle(MathF.Asin(x));
	}

	public static Angle Acos(float x)
	{
		return new Angle(MathF.Acos(x));
	}

	public readonly Angle Round(float roundToNearestDeg)
	{
		return (MathF.Round(Deg / roundToNearestDeg) * roundToNearestDeg).Degrees();
	}

	public readonly Angle Normalized()
	{
		float num;
		for (num = Rad; num < -(float)Math.PI; num += (float)Math.PI * 2f)
		{
		}
		while (num > (float)Math.PI)
		{
			num -= (float)Math.PI * 2f;
		}
		return new Angle(num);
	}

	public readonly bool AlmostEqual(Angle other, float epsRad)
	{
		return Math.Abs((this - other).Normalized().Rad) <= epsRad;
	}

	public readonly bool Equals(Angle other)
	{
		return Rad == other.Rad;
	}

	public override readonly bool Equals(object? obj)
	{
		if (obj is Angle other)
		{
			return Equals(other);
		}
		return false;
	}

	public override readonly int GetHashCode()
	{
		return Rad.GetHashCode();
	}

	public override readonly string ToString()
	{
		return Deg.ToString("f0");
	}
}
