using System;

namespace Qareen.Core;

/// <summary>
/// The contract between the add-in and the template. Parameters are found by shared GUID, so renaming a type, a sheet
/// or even a parameter label never breaks the link. Source: 03-البارامترات المشتركة/AR-SharedParameters.txt.
/// </summary>
public static class Template
{
    public static readonly Guid ElementCode = new("779c82c4-6d79-4639-9b5c-2c92086671a8");
    public static readonly Guid ElementUse = new("d4ef778d-6310-49b4-b77f-dfd11d990dfc");
    public static readonly Guid ElementStage = new("b242b14c-9ccc-4883-9980-58add5702f8a");
    public static readonly Guid SheetStage = new("11dc0f14-a34f-4ad9-aeaa-be3659aee563");
    public static readonly Guid SheetStatus = new("2a4a04cb-5abd-41b6-afc6-fb4a19d1131f");
    public static readonly Guid SheetOwner = new("244962b9-0374-464d-9d78-199e9d7e6675");
    public static readonly Guid OfficeName = new("226fd2df-069d-48a1-abb2-1aa62bd91495");
    public static readonly Guid MainColour = new("9349ac35-a57d-4075-878c-19d9ab083325");

    public static readonly Guid SheetContainer = new("16fa74e4-9370-4775-86c7-75f0c42ea405");

    /// <summary>Line styles of the title blocks; their project colours are the template's live palette.</summary>
    public const string FrameStyle = "هوية - إطار";
    public const string AccentStyle = "هوية - ذهبي";
    public const string FillType = "هوية - لون أساسي";
    public const string LogoFamily = "هوية - شعار المكتب";
}
