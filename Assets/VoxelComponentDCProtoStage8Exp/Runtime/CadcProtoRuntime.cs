using UnityEngine;

namespace VoxelComponentDCProtoStage8Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage8Exp");
        }
    }
}
