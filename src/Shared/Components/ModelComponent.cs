using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct ModelComponent
{
    public string ModelPath;
    
    public ModelComponent(string modelPath)
    {
        ModelPath = modelPath;
    }
}
