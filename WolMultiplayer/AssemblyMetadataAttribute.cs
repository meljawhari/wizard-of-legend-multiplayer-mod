namespace System.Reflection
{
    // .NET has this attribute from 4.5 on, the game's .NET 3.5 does not. The project writes with it into the DLL that the mod was made with AI
    // (AssemblyMetadata in WolMultiplayer.csproj). As it is our own and internal, the game loads it from here and no other mod meets it.
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    internal sealed class AssemblyMetadataAttribute : Attribute
    {
        public AssemblyMetadataAttribute(string key, string value)
        {
            Key = key;
            Value = value;
        }

        public string Key { get; }
        public string Value { get; }
    }
}
