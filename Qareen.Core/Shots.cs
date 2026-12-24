using System.Collections.Generic;

namespace Qareen.Core;

/// <summary>How the pictures look before they go to a renderer.</summary>
public enum ShotLook { AsShown, Shaded, Lines }

/// <summary>A saved 3D view. Perspectives are what a person sees.</summary>
public sealed class Camera
{
    public Camera(string key, string name, bool isPerspective) { Key = key; Name = name; IsPerspective = isPerspective; }
    public string Key { get; }
    public string Name { get; }
    public bool IsPerspective { get; }
}

public sealed class ShotRequest
{
    public ShotRequest(IReadOnlyList<string> cameraKeys, bool aroundBuilding, int width, ShotLook look) { CameraKeys = cameraKeys; AroundBuilding = aroundBuilding; Width = width; Look = look; }
    public IReadOnlyList<string> CameraKeys { get; }

    /// <summary>Also stand at the four corners and above; the cameras stay in the project to be moved later.</summary>
    public bool AroundBuilding { get; }

    /// <summary>In pixels.</summary>
    public int Width { get; }
    public ShotLook Look { get; }

    /// <summary>Saved beside the pictures, to be pasted with them.</summary>
    public const string Prompt = "حوّل هذه اللقطة إلى رندر معماري واقعي. حافظ على شكل المبنى كما هو: الكتل والفتحات والنسب وزاوية الكاميرا. لا تضف أدوارًا أو نوافذ ولا تحذفها. إضاءة نهارية طبيعية، ومواد واقعية، وتشجير بسيط مناسب للسعودية.\r\n\r\nTurn this view into a photorealistic architectural render. Keep the building exactly as it is: massing, openings, proportions and camera angle. Do not add or remove floors or windows. Natural daylight, realistic materials, simple planting that suits Saudi Arabia.\r\n";
}
