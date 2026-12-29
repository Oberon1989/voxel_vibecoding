using UnityEngine;

namespace VoxelComponentDCProtoStage10Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage10Exp");
        }
    }
}
