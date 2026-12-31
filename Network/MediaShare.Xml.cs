using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace CloudCoreMediaPlayer;

internal sealed partial class MediaShare
{
    private string DeviceXml() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <root xmlns="urn:schemas-upnp-org:device-1-0" xmlns:dlna="urn:schemas-dlna-org:device-1-0">
        <specVersion><major>1</major><minor>0</minor></specVersion>
        <URLBase>{_url}/</URLBase>
        <device><deviceType>{Device}</deviceType><friendlyName>CC Player</friendlyName>
        <manufacturer>CloudCoreSoft</manufacturer><manufacturerURL>https://cloudcoresoft.com/</manufacturerURL>
        <modelName>CC Player</modelName><UDN>{_id}</UDN><dlna:X_DLNADOC>DMS-1.50</dlna:X_DLNADOC>
        <serviceList>
        <service><serviceType>{Contents}</serviceType><serviceId>urn:upnp-org:serviceId:ContentDirectory</serviceId>
        <SCPDURL>/content.xml</SCPDURL><controlURL>/content</controlURL><eventSubURL>/events/content</eventSubURL></service>
        <service><serviceType>{Manager}</serviceType><serviceId>urn:upnp-org:serviceId:ConnectionManager</serviceId>
        <SCPDURL>/manager.xml</SCPDURL><controlURL>/manager</controlURL><eventSubURL>/events/manager</eventSubURL></service>
        </serviceList></device></root>
        """;

    internal static string Scpd(bool content)
    {
        XNamespace ns = "urn:schemas-upnp-org:service-1-0";
        var actions = new XElement(ns + "actionList");
        var vars = new XElement(ns + "serviceStateTable");
        var names = new HashSet<string>();
        void Add(string action, string ins, string outs)
        {
            var args = new XElement(ns + "argumentList");
            foreach (var (list, direction) in new[] { (ins, "in"), (outs, "out") })
            foreach (string key in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string type = key is "StartingIndex" or "RequestedCount" or "NumberReturned" or "TotalMatches" or "UpdateID" or "Id" ? "ui4" : "string";
                if (names.Add(key))
                    vars.Add(new XElement(ns + "stateVariable", new XAttribute("sendEvents", "no"),
                        new XElement(ns + "name", key), new XElement(ns + "dataType", type)));
                args.Add(new XElement(ns + "argument", new XElement(ns + "name", key),
                    new XElement(ns + "direction", direction), new XElement(ns + "relatedStateVariable", key)));
            }
            actions.Add(new XElement(ns + "action", new XElement(ns + "name", action), args));
        }
        if (content)
        {
            Add("Browse", "ObjectID BrowseFlag Filter StartingIndex RequestedCount SortCriteria", "Result NumberReturned TotalMatches UpdateID");
            Add("GetSearchCapabilities", "", "SearchCaps");
            Add("GetSortCapabilities", "", "SortCaps");
            Add("GetSystemUpdateID", "", "Id");
        }
        else
        {
            Add("GetProtocolInfo", "", "Source Sink");
            Add("GetCurrentConnectionIDs", "", "ConnectionIDs");
        }
        return new XElement(ns + "scpd", new XElement(ns + "specVersion", new XElement(ns + "major", 1), new XElement(ns + "minor", 0)), actions, vars).ToString();
    }

    internal static string? Soap(string body, bool content, string url, string mime, string title, long length)
    {
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        XNamespace service = content ? Contents : Manager;
        XElement? action;
        try
        {
            using var reader = XmlReader.Create(new StringReader(body), new XmlReaderSettings
                { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 24576 });
            action = XElement.Load(reader).Element(soap + "Body")?.Elements().FirstOrDefault();
        }
        catch (XmlException) { return null; }
        if (action == null || action.Name.Namespace != service) return null;
        string protocol = $"http-get:*:{mime}:*";
        var response = new XElement(service + (action.Name.LocalName + "Response"), new XAttribute(XNamespace.Xmlns + "u", service));
        switch (action.Name.LocalName)
        {
            case "GetSearchCapabilities" when content: response.Add(new XElement("SearchCaps", "")); break;
            case "GetSortCapabilities" when content: response.Add(new XElement("SortCaps", "")); break;
            case "GetSystemUpdateID" when content: response.Add(new XElement("Id", 1)); break;
            case "GetCurrentConnectionIDs" when !content: response.Add(new XElement("ConnectionIDs", "")); break;
            case "GetProtocolInfo" when !content: response.Add(new XElement("Source", protocol), new XElement("Sink", "")); break;
            case "Browse" when content:
                string Field(string field) => action.Elements().FirstOrDefault(e => e.Name.LocalName == field)?.Value.Trim() ?? "";
                XNamespace didl = "urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/";
                XNamespace dc = "http://purl.org/dc/elements/1.1/";
                XNamespace upnp = "urn:schemas-upnp-org:metadata-1-0/upnp/";
                var result = new XElement(didl + "DIDL-Lite", new XAttribute(XNamespace.Xmlns + "dc", dc),
                    new XAttribute(XNamespace.Xmlns + "upnp", upnp));
                bool meta = Field("BrowseFlag") == "BrowseMetadata";
                bool root = Field("ObjectID") == "0";
                int total = root || (meta && Field("ObjectID") == "1") ? 1 : 0;
                if (meta && root)
                    result.Add(new XElement(didl + "container", new XAttribute("id", "0"), new XAttribute("parentID", "-1"),
                        new XAttribute("restricted", "1"), new XAttribute("childCount", "1"),
                        new XElement(dc + "title", "CC Player"), new XElement(upnp + "class", "object.container")));
                else if (total == 1 && (meta || Field("StartingIndex") is "" or "0"))
                    result.Add(new XElement(didl + "item", new XAttribute("id", "1"), new XAttribute("parentID", "0"),
                        new XAttribute("restricted", "1"), new XElement(dc + "title", title),
                        new XElement(upnp + "class", mime.StartsWith("audio/") ? "object.item.audioItem.musicTrack" : "object.item.videoItem"),
                        new XElement(didl + "res", new XAttribute("protocolInfo", protocol), new XAttribute("size", length), url + "/media")));
                response.Add(new XElement("Result", result.ToString(SaveOptions.DisableFormatting)),
                    new XElement("NumberReturned", result.HasElements ? 1 : 0), new XElement("TotalMatches", total), new XElement("UpdateID", 1));
                break;
            default: return null;
        }
        return new XElement(soap + "Envelope", new XAttribute(XNamespace.Xmlns + "s", soap),
            new XAttribute(soap + "encodingStyle", "http://schemas.xmlsoap.org/soap/encoding/"),
            new XElement(soap + "Body", response)).ToString(SaveOptions.DisableFormatting);
    }
}
