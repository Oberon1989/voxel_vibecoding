using UnityEngine;

namespace VoxelPlanetEngine.Characters
{
    /// <summary>
    /// Quick procedural walk cycle for the downloaded protective-suit rig (it ships without any
    /// animation clips). Bones are rotated about the character's <b>world right axis</b> from the
    /// rest pose captured at Start, so the result does not depend on the rig's local bone axes:
    /// thigh and arm swing, knees bend while the leg is behind, amplitude follows walking speed
    /// and the pose fades back to rest when standing.
    ///
    /// Sign of the swing depends on the model's forward axis; if the character walks backwards,
    /// flip <see cref="_swingSign"/> (and <see cref="_kneeSign"/>/<see cref="_armSign"/> in the same
    /// way) on the prefab.
    /// </summary>
    [AddComponentMenu("Voxel Planet/Humanoid Walk")]
    public sealed class HumanoidWalk : MonoBehaviour
    {
        [Header("Driver")]
        [SerializeField] PlanetCharacterMotor _motor;

        [Header("Bones (auto-filled by name when empty)")]
        [SerializeField] Transform _thighLeft;
        [SerializeField] Transform _calfLeft;
        [SerializeField] Transform _thighRight;
        [SerializeField] Transform _calfRight;
        [SerializeField] Transform _armLeft;
        [SerializeField] Transform _forearmLeft;
        [SerializeField] Transform _armRight;
        [SerializeField] Transform _forearmRight;
        [SerializeField] Transform _spine;

        [Header("Tuning")]
        [SerializeField] float _strideDegrees = 34f;
        [SerializeField] float _kneeDegrees = 55f;
        [SerializeField] float _armDegrees = 28f;
        [SerializeField] float _stepFrequency = 1.75f;
        [SerializeField] float _referenceSpeed = 4.5f;
        [SerializeField] float _swingSign = -1f;
        [SerializeField] float _kneeSign = 1f;
        [SerializeField] float _armSign = 1f;
        [SerializeField] float _spineLean = 4f;

        Transform[] _bones;
        Quaternion[] _rest;
        float _phase;
        bool _ready;

        void Start()
        {
            AutoBind();
            CaptureRest();
            _ready = true;
        }

        /// <summary>Resolves missing bone references by their names in the ripped rig.</summary>
        public void AutoBind()
        {
            if (_motor == null)
            {
                _motor = GetComponentInParent<PlanetCharacterMotor>();
            }

            if (_thighLeft == null) _thighLeft = FindBone("thigh_l");
            if (_calfLeft == null) _calfLeft = FindBone("calf_l");
            if (_thighRight == null) _thighRight = FindBone("thigh_r");
            if (_calfRight == null) _calfRight = FindBone("calf_r");
            if (_armLeft == null) _armLeft = FindBone("upperarm_l");
            if (_forearmLeft == null) _forearmLeft = FindBone("lowerarm_l");
            if (_armRight == null) _armRight = FindBone("upperarm_r");
            if (_forearmRight == null) _forearmRight = FindBone("lowerarm_r");
            if (_spine == null) _spine = FindBone("spine_02");
        }

        Transform FindBone(string boneName)
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == boneName)
                {
                    return all[i];
                }
            }
            return null;
        }

        void CaptureRest()
        {
            _bones = new[] { _thighLeft, _calfLeft, _thighRight, _calfRight,
                             _armLeft, _forearmLeft, _armRight, _forearmRight, _spine };
            _rest = new Quaternion[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _rest[i] = _bones[i] != null ? _bones[i].rotation : Quaternion.identity;
            }
        }

        void LateUpdate()
        {
            if (!_ready)
            {
                return;
            }

            float speed = _motor != null ? _motor.HorizontalSpeed : 0f;
            float blend = Mathf.Clamp01(speed / Mathf.Max(0.01f, _referenceSpeed));
            float dt = Time.deltaTime;

            if (blend > 0.01f)
            {
                _phase += dt * Mathf.PI * 2f * _stepFrequency * Mathf.Max(0.35f, blend);
            }
            else
            {
                _phase = Mathf.MoveTowards(_phase % (Mathf.PI * 2f), 0f, dt * 2f);
            }

            Vector3 right = _motor != null ? _motor.transform.right : transform.right;
            float s = Mathf.Sin(_phase) * blend;

            // The legs are mirrored; the knees bend only while their leg is behind the body.
            float left = s * _strideDegrees * _swingSign;
            float rightLeg = -s * _strideDegrees * _swingSign;
            float kneeLeft = Mathf.Max(0f, -s) * _kneeDegrees * _kneeSign;
            float kneeRight = Mathf.Max(0f, s) * _kneeDegrees * _kneeSign;

            // Arms counter-swing the legs.
            float armLeft = -s * _armDegrees * _armSign;
            float armRight = s * _armDegrees * _armSign;
            float forearmLeft = Mathf.Max(0f, -s) * _armDegrees * 0.7f * _armSign;
            float forearmRight = Mathf.Max(0f, s) * _armDegrees * 0.7f * _armSign;

            Apply(0, _thighLeft, left, right);
            Apply(1, _calfLeft, kneeLeft, right);
            Apply(2, _thighRight, rightLeg, right);
            Apply(3, _calfRight, kneeRight, right);
            Apply(4, _armLeft, armLeft, right);
            Apply(5, _forearmLeft, forearmLeft, right);
            Apply(6, _armRight, armRight, right);
            Apply(7, _forearmRight, forearmRight, right);
            Apply(8, _spine, _spineLean * blend, right);
        }

        void Apply(int index, Transform bone, float degrees, Vector3 axis)
        {
            if (bone == null || _rest == null)
            {
                return;
            }
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * _rest[index];
        }
    }
}
