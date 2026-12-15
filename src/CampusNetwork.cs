using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace BitWeb
{
    internal static class CampusNetwork
    {
        // The first slots of each dual interface follow netlistmgr.h. The typed
        // call to GetAdapterId avoids exposing a GUID via late-bound IDispatch.
        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IListManager
        {
            void SkipGetNetworks();
            void SkipGetNetwork();
            IConnections GetNetworkConnections();
        }

        [ComImport, Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IConnections
        {
            void SkipNewEnum();
            [PreserveSig] int Next(uint count, out IConnection item, out uint fetched);
        }

        [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IConnection
        {
            INetwork GetNetwork();
            void SkipInternet();
            [return: MarshalAs(UnmanagedType.VariantBool)] bool IsConnected();
            void SkipConnectivity();
            void SkipConnectionId();
            Guid GetAdapterId();
        }

        [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface INetwork
        {
            [return: MarshalAs(UnmanagedType.BStr)] string GetName();
        }

        private static bool IsCampusWifi(Guid adapter)
        {
            Guid clsid = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
            IListManager manager = (IListManager)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid));
            IConnections list = null;
            try
            {
                list = manager.GetNetworkConnections();
                IConnection item;
                uint count;
                while (list.Next(1, out item, out count) == 0 && count == 1)
                {
                    try
                    {
                        if (item.GetAdapterId() != adapter || !item.IsConnected()) continue;
                        INetwork network = item.GetNetwork();
                        try
                        {
                            if (String.Equals(network.GetName(), "BIT-Web", StringComparison.Ordinal)) return true;
                        }
                        finally { Marshal.ReleaseComObject(network); }
                    }
                    finally { Marshal.ReleaseComObject(item); }
                }
                return false;
            }
            finally
            {
                if (list != null) Marshal.ReleaseComObject(list);
                Marshal.ReleaseComObject(manager);
            }
        }

        private static bool IsPrivateV4(IPAddress address)
        {
            return address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] == 10;
        }

        internal static string GetAddress()
        {
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 ||
                        nic.OperationalStatus != OperationalStatus.Up) continue;
                    IPInterfaceProperties ip = nic.GetIPProperties();
                    bool hasGateway = false, hasDns = false;
                    foreach (GatewayIPAddressInformation gateway in ip.GatewayAddresses)
                        if (IsPrivateV4(gateway.Address)) hasGateway = true;
                    foreach (IPAddress dns in ip.DnsAddresses)
                        if (dns.ToString() == "10.0.32.32" || dns.ToString() == "10.0.32.33") hasDns = true;
                    Guid adapter;
                    if (!hasGateway || !hasDns || !Guid.TryParse(nic.Id, out adapter) || !IsCampusWifi(adapter)) continue;
                    foreach (UnicastIPAddressInformation local in ip.UnicastAddresses)
                        if (IsPrivateV4(local.Address) && local.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred)
                            return local.Address.ToString();
                }
            }
            catch (COMException) { }
            catch (NetworkInformationException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        internal static bool MatchesRoute(string localIp, string targetIp)
        {
            IPAddress local, target;
            if (!IPAddress.TryParse(localIp, out local) || !IPAddress.TryParse(targetIp, out target) ||
                local.AddressFamily != AddressFamily.InterNetwork || target.AddressFamily != AddressFamily.InterNetwork)
                return false;
            try
            {
                // UDP Connect selects an outgoing interface without sending a datagram.
                using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.Connect(target, 80);
                    IPEndPoint selected = socket.LocalEndPoint as IPEndPoint;
                    return selected != null && local.Equals(selected.Address);
                }
            }
            catch (SocketException) { return false; }
        }
    }
}
