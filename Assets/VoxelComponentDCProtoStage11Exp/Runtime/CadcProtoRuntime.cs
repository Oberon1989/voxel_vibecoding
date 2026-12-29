using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp
{
    public static class CadcProtoRuntime
    {
        public static ComputeShader LoadShader()
        {
            return Resources.Load<ComputeShader>("CadcProtoStage11Exp");
        }
    }
}
