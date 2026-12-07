using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AllInSect
{
    internal sealed class PokerCharacterRig : IDisposable
    {
        private readonly Mesh mesh;
        private readonly Transform root, head;
        private readonly Arm[] arms;
        public float Height { get; }
        public Vector3 LabelPosition => root.TransformPoint(new Vector3(0, Height + .08f, 0));
        public Vector3 HeadPosition => head.position;

        public PokerCharacterRig(string model, Transform seat, Material skin, bool armsOnly)
        {
            var asset = Resources.Load<TextAsset>($"PokerCharacters/{model}_Rig");
            using var reader = new BinaryReader(new MemoryStream(asset.bytes));
            if (reader.ReadInt32() != 0x31524750) throw new InvalidDataException("Unknown poker character mesh format.");
            int vertexCount = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            Height = reader.ReadSingle();
            float neck = reader.ReadSingle();
            float shoulderHeight = reader.ReadSingle();
            float shoulder = reader.ReadSingle();
            float elbow = reader.ReadSingle();
            float wrist = reader.ReadSingle();

            root = Joint(model, seat, Vector3.up * .025f);
            head = Joint("Head", root, new Vector3(0, neck, 0));
            arms = new[]
            {
                new Arm(root, -1, shoulderHeight, shoulder, elbow, wrist),
                new Arm(root, 1, shoulderHeight, shoulder, elbow, wrist)
            };
            var bones = new[] { root, head, arms[0].Shoulder, arms[0].Elbow, arms[0].Wrist,
                arms[1].Shoulder, arms[1].Elbow, arms[1].Wrist };
            var positions = new Vector3[vertexCount];
            var uv = new Vector2[vertexCount];
            var weights = new BoneWeight[vertexCount];
            var armVertex = new bool[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                int bone = reader.ReadByte();
                int other = reader.ReadByte();
                armVertex[i] = reader.ReadByte() == 1;
                float weight = reader.ReadSingle();
                if (weight < .5f) (bone, other, weight) = (other, bone, 1 - weight);
                weights[i] = new BoneWeight { boneIndex0 = bone, boneIndex1 = other, weight0 = weight, weight1 = 1 - weight };
            }
            var triangles = new int[indexCount];
            var sleeves = new List<int>();
            for (int i = 0; i < indexCount; i += 3)
            {
                int a = reader.ReadUInt16(), b = reader.ReadUInt16(), c = reader.ReadUInt16();
                triangles[i] = a;
                triangles[i + 1] = b;
                triangles[i + 2] = c;
                if (armVertex[a] && armVertex[b] && armVertex[c])
                {
                    sleeves.Add(a);
                    sleeves.Add(b);
                    sleeves.Add(c);
                }
            }

            var bindPoses = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                bindPoses[i] = bones[i].worldToLocalMatrix * root.localToWorldMatrix;
            mesh = new Mesh { name = model, vertices = positions, uv = uv, triangles = triangles,
                boneWeights = weights, bindposes = bindPoses };
            mesh.RecalculateNormals();
            if (armsOnly) mesh.SetTriangles(sleeves, 0);

            var renderer = root.gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = skin;
            renderer.rootBone = root;
            renderer.bones = bones;
            renderer.quality = SkinQuality.Bone2;
            renderer.localBounds = new Bounds(Vector3.up * (Height * .5f), new Vector3(1.7f, Height + .35f, 1.5f));
            if (armsOnly) renderer.shadowCastingMode = ShadowCastingMode.Off;
            Pose(0, 0, 0);
        }

        public void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        public void Pose(float yaw, float pitch, float lift)
        {
            head.localRotation = Quaternion.Euler(Mathf.Clamp(pitch, -30, 30) + lift * 8,
                Mathf.Clamp(yaw, -72, 72), 0);
            foreach (var arm in arms) arm.Pose(lift);
        }

        public Vector3 CardPosition(int index)
        {
            var wrist = arms[index].Wrist;
            return wrist.position + root.up * .059f + root.forward * .026f - root.right * (arms[index].Side * .03f);
        }

        public Quaternion CardRotation(int index) =>
            root.rotation * Quaternion.Euler(14, 0, index == 0 ? 8 : -8);

        public void Dispose()
        {
            Object.Destroy(root.gameObject);
            Object.Destroy(mesh);
        }

        private static Transform Joint(string name, Transform parent, Vector3 position)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = position;
            return joint;
        }

        private sealed class Arm
        {
            public readonly Transform Shoulder, Elbow, Wrist;
            public readonly int Side;
            private readonly float upper, lower, height;
            private readonly Vector3 armAxis;
            private readonly Transform root;

            public Arm(Transform root, int side, float height, float shoulder, float elbow, float wrist)
            {
                this.root = root;
                this.height = height;
                Side = side;
                upper = elbow - shoulder;
                lower = wrist - elbow;
                armAxis = side * Vector3.right;
                Shoulder = Joint(side < 0 ? "Left shoulder" : "Right shoulder", root, new Vector3(side * shoulder, height, 0));
                Elbow = Joint("Elbow", Shoulder, armAxis * upper);
                Wrist = Joint("Wrist", Elbow, armAxis * lower);
            }

            public void Pose(float lift)
            {
                var socket = Shoulder.localPosition;
                var rest = new Vector3(Side * .17f, height - .265f, .29f);
                var raised = new Vector3(Side * .073f, height + .055f, .37f);
                var aim = Vector3.Lerp(rest, raised, lift) - socket;
                var direction = aim.normalized;
                float distance = Mathf.Clamp(aim.magnitude, Mathf.Abs(upper - lower) + .002f, upper + lower - .002f);
                float forward = (upper * upper - lower * lower + distance * distance) / (2 * distance);
                float outward = Mathf.Sqrt(Mathf.Max(0, upper * upper - forward * forward));
                var elbowPlane = Vector3.ProjectOnPlane(new Vector3(Side * .61f, -1, -.22f), direction).normalized;
                var toElbow = direction * forward + elbowPlane * outward;
                Shoulder.localRotation = Quaternion.FromToRotation(armAxis, toElbow);
                var forearm = Quaternion.FromToRotation(armAxis, direction * distance - toElbow);
                Elbow.localRotation = Quaternion.Inverse(Shoulder.localRotation) * forearm;
                var fingers = Vector3.Lerp(new Vector3(-Side * .2f, -.12f, 1), new Vector3(-Side * .35f, 1, .2f), lift);
                Wrist.rotation = root.rotation * Quaternion.FromToRotation(armAxis, fingers);
            }
        }
    }
}
