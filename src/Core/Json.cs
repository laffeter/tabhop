using System.IO;
using System.Runtime.Serialization.Json;

namespace Everytab.Core
{
    public static class Json
    {
        private static DataContractJsonSerializer For<T>() =>
            new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

        public static byte[] Write<T>(T value)
        {
            using (var ms = new MemoryStream())
            {
                For<T>().WriteObject(ms, value);
                return ms.ToArray();
            }
        }

        public static T Read<T>(Stream stream) => (T)For<T>().ReadObject(stream)!;
    }
}
