using System;
using System.IO;
using System.Reflection;
using System.Text;
using BinaryReader = System.IO.BinaryReader;
using BinaryWriter = System.IO.BinaryWriter;
using TaleWorlds.Library;

namespace DismembermentCoopCompat
{
    /// <summary>A handful of numbers as bytes. Reading refuses anything that isn't a sensible number.</summary>
    internal sealed class Pack
    {
        private const float Most = 100000f;
        private readonly MemoryStream _stream;
        private readonly BinaryWriter _out;
        private readonly BinaryReader _in;

        internal Pack() { _stream = new MemoryStream(); _out = new BinaryWriter(_stream, Encoding.UTF8); }
        internal Pack(byte[] data) { _stream = new MemoryStream(data ?? new byte[0]); _in = new BinaryReader(_stream, Encoding.UTF8); }

        internal byte[] Bytes() { _out.Flush(); return _stream.ToArray(); }

        internal static FieldInfo Knows(FieldInfo field)
        {
            Type t = field.FieldType;
            return t == typeof(Vec3) || t == typeof(float) || t == typeof(int) || t == typeof(bool) || t.IsEnum ? field : null;
        }

        internal void Text(string text) { _out.Write(text); }
        internal string Text() { string text = _in.ReadString(); if (text.Length > 40) throw new InvalidDataException("too long"); return text; }
        internal void Number(int number) { _out.Write(number); }
        internal int Number() { return _in.ReadInt32(); }
        internal void Flag(bool flag) { _out.Write(flag); }
        internal bool Flag() { return _in.ReadBoolean(); }

        internal void Put(object of, FieldInfo[] fields)
        {
            foreach (FieldInfo field in fields)
            {
                object value = field.GetValue(of);
                if (value is Vec3) { var v = (Vec3)value; _out.Write(v.x); _out.Write(v.y); _out.Write(v.z); }
                else if (value is float) _out.Write((float)value);
                else if (value is bool) _out.Write((bool)value);
                else _out.Write(Convert.ToInt32(value));
            }
        }

        internal void Get(object to, FieldInfo[] fields)
        {
            foreach (FieldInfo field in fields)
            {
                Type t = field.FieldType;
                object value;
                if (t == typeof(Vec3)) value = new Vec3(Real(), Real(), Real());
                else if (t == typeof(float)) value = Real();
                else if (t == typeof(bool)) value = _in.ReadBoolean();
                else
                {
                    value = _in.ReadInt32();
                    if (t.IsEnum)
                    {
                        value = Enum.ToObject(t, (int)value);
                        if (!Enum.IsDefined(t, value)) throw new InvalidDataException("unknown " + t.Name);
                    }
                }
                field.SetValue(to, value);
            }
        }

        private float Real()
        {
            float number = _in.ReadSingle();
            if (float.IsNaN(number) || number > Most || number < -Most) throw new InvalidDataException("not a sensible number");
            return number;
        }

        internal static void Copy(object from, object to, FieldInfo[] fields) { foreach (FieldInfo field in fields) field.SetValue(to, field.GetValue(from)); }
    }
}
