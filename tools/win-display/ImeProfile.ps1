# Activates an input-method profile through Text Services Framework for the whole session.
#   powershell -STA -File tools\win-display\ImeProfile.ps1 ja     the Microsoft Japanese IME
#   powershell -STA -File tools\win-display\ImeProfile.ps1 en     the US keyboard
#   powershell -STA -File tools\win-display\ImeProfile.ps1 on|off  opens or closes the IME (the key a Japanese keyboard has)
param([string]$Which = 'ja')
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
[ComImport, Guid("71c6e74c-0f28-11d8-a82a-00065b84435c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ITfInputProcessorProfileMgr
{
    [PreserveSig] int ActivateProfile(uint profileType, ushort langid, ref Guid clsid, ref Guid profile, IntPtr hkl, uint flags);
}
[ComImport, Guid("aa80e801-2021-11d2-93e0-0060b067b86e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ITfThreadMgr
{
    [PreserveSig] int Activate(out uint clientId);
    [PreserveSig] int Deactivate();
    [PreserveSig] int CreateDocumentMgr(out IntPtr d);
    [PreserveSig] int EnumDocumentMgrs(out IntPtr e);
    [PreserveSig] int GetFocus(out IntPtr d);
    [PreserveSig] int SetFocus(IntPtr d);
    [PreserveSig] int AssociateFocus(IntPtr hwnd, IntPtr d, out IntPtr prev);
    [PreserveSig] int IsThreadFocus(out int f);
    [PreserveSig] int GetFunctionProvider(ref Guid g, out IntPtr p);
    [PreserveSig] int EnumFunctionProviders(out IntPtr e);
    [PreserveSig] int GetGlobalCompartment([MarshalAs(UnmanagedType.Interface)] out ITfCompartmentMgr m);
}
[ComImport, Guid("7dcf57ac-18ad-438b-824d-979bffb74b7c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ITfCompartmentMgr
{
    [PreserveSig] int GetCompartment(ref Guid g, [MarshalAs(UnmanagedType.Interface)] out ITfCompartment c);
}
[ComImport, Guid("bb08f7a9-607a-4384-8623-056892b64371"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ITfCompartment
{
    [PreserveSig] int SetValue(uint clientId, [In, MarshalAs(UnmanagedType.Struct)] ref object v);
}
public static class Tsf
{
    public static int Open(bool open)
    {
        var tm = (ITfThreadMgr)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("529A9E6B-6587-4F23-AB9E-9C7D683E3C50")));
        uint id; int r = tm.Activate(out id); if (r != 0) return r;
        ITfCompartmentMgr cm; r = tm.GetGlobalCompartment(out cm); if (r != 0) return r;
        var g = new Guid("58273AAD-01BB-4164-95DF-FE4B7ECE5E8F"); ITfCompartment c; r = cm.GetCompartment(ref g, out c); if (r != 0) return r;
        object v = open ? 1 : 0; r = c.SetValue(id, ref v);
        tm.Deactivate(); return r;
    }
    public static int Activate(uint type, ushort lang, Guid clsid, Guid profile, long hkl)
    {
        var mgr = (ITfInputProcessorProfileMgr)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("33C53A50-F456-4884-B049-85FD643ECFED")));
        return mgr.ActivateProfile(type, lang, ref clsid, ref profile, (IntPtr)hkl, 0x20000001); // FORSESSION | ENABLEPROFILE
    }
}
'@
if ($Which -eq 'on' -or $Which -eq 'off') {
  $r = [Tsf]::Open($Which -eq 'on')
} elseif ($Which -eq 'ja') {
  $r = [Tsf]::Activate(1, 0x411, [Guid]'03B5835F-F03C-411B-9CE2-AA23E1171E36', [Guid]'A76C93D9-5523-4E90-AAFA-4DB112F9AC76', 0)
} else {
  $r = [Tsf]::Activate(2, 0x409, [Guid]::Empty, [Guid]::Empty, 0x04090409)
}
"ActivateProfile($Which) = 0x" + $r.ToString('X8')
