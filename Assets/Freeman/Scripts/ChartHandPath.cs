using System;
using System.Collections.Generic;
using UnityEngine;

namespace Freeman
{
    public sealed class ChartHandPath
    {
        readonly struct Node
        {
            public readonly double Beat;
            public readonly Vector3 Position, Velocity;
            public Node(double beat, Vector3 position, Vector3 velocity)
            { Beat = beat; Position = position; Velocity = velocity; }
        }

        readonly List<Node> nodes = new List<Node>();
        readonly double decay;

        public ChartHandPath(Beatmap map, bool right, float reach = 1, float stride = 1)
        {
            double approachBeats = map.ApproachSeconds * map.Bpm / 60;
            decay = approachBeats / 8;
            double holdEnd = double.NegativeInfinity;
            foreach (var note in map.Notes)
            {
                if (note.RightHand != right) continue;
                double beat = note.Beat;
                var position = map.WorldPosition(note, beat, reach, stride);
                if (beat > holdEnd)
                {
                    var direction = note.Swing.HasValue ? map.WorldSwingDirection(note) * reach : position - map.TrailPosition(beat, stride);
                    nodes.Add(new Node(beat, position, direction * (float)(3.2 / approachBeats)));
                }
                for (int index = 1; index < note.Hold.Length; index++)
                {
                    double nextBeat = note.Hold[index].Beat;
                    var next = map.WorldPosition(note, nextBeat, reach, stride);
                    var velocity = (next - position) / (float)(nextBeat - beat);
                    nodes.Add(new Node(beat, position, velocity));
                    nodes.Add(new Node(nextBeat, next, velocity));
                    beat = nextBeat; position = next; holdEnd = beat;
                }
            }
        }

        public bool TryPosition(double beat, float reach, out Vector3 position)
        {
            position = default;
            if (nodes.Count == 0) return false;
            int first = 0, end = nodes.Count;
            while (first < end)
            {
                int middle = first + (end - first) / 2;
                if (nodes[middle].Beat <= beat) first = middle + 1; else end = middle;
            }
            if (first == 0 || first == nodes.Count)
            {
                bool before = first == 0;
                var node = before ? nodes[0] : nodes[first - 1];
                double offset = decay * (1 - Math.Exp(-Math.Abs(beat - node.Beat) / decay));
                position = node.Position + node.Velocity * (float)(before ? -offset : offset);
            }
            else position = Between(nodes[first - 1], nodes[first], beat);
            position *= reach;
            return true;
        }

        Vector3 Between(Node start, Node end, double beat)
        {
            double length = end.Beat - start.Beat, fraction = (beat - start.Beat) / length;
            var secant = (end.Position - start.Position) / (float)length;
            double half = length / (2 * decay), phase = 2 * fraction - 1;
            if (half < .001)
            {
                double inv = 1 - fraction;
                return Vector3.LerpUnclamped(start.Position, end.Position, (float)(fraction * fraction * (3 - 2 * fraction)))
                    + (float)(length * fraction * inv) * ((float)inv * start.Velocity - (float)fraction * end.Velocity);
            }
            // Scale the web's sinh/cosh weights by cosh(half) to avoid overflow across long rests.
            double forward = Math.Exp(-2 * half * (1 - fraction)), back = Math.Exp(-2 * half * fraction);
            double denom = 1 + Math.Exp(-2 * half), tanh = Math.Tanh(half);
            double even = decay * ((forward + back) / denom - 1) / tanh;
            double odd = decay * ((forward - back) / denom - tanh * phase) / (1 - tanh / half);
            return start.Position + secant * (float)(beat - start.Beat) + (end.Velocity - start.Velocity) * (float)(even / 2)
                + ((start.Velocity + end.Velocity) * .5f - secant) * (float)odd;
        }
    }
}
