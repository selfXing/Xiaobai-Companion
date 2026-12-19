// Known fingerprints of the original distribution. Local builds of speech
// helpers have different PE timestamps and assembly IDs. The optional setup
// compiles them and binds those exact binaries to that build of the app.
#if !LOCAL_HOSTS
internal static class HelperAssets
{
  internal const string Voice = "VoiceHost.exe|8704|C2A63877BA16DE38548A3B18B05497F0EEBEB0BFBA1C8E5F3FEFFA08617D40A6";
  internal const string Hearing = "ListenHost.exe|10752|264CC28D46FAAB44E9476519C2717CBA5141B3786132E8A805D8F31E13C91E26";
}
#endif
