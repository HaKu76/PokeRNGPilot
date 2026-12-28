using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;

class TrackerReader {
    const BindingFlags Hidden = BindingFlags.NonPublic;
    static void Main(string[] args) {
        bool overlays = args[0] == "field";
        var type = Assembly.LoadFrom(overlays ? "build/Nds/PokeRNGPilot.exe" : "dist/PokeRNGPilot.exe").GetType("PartyReader", true);
        if (overlays) {
            var locate = type.GetMethod("LocateField5", Hidden | BindingFlags.Instance);
            var files = Directory.GetFiles(args[1], "*.bin");
            if (files.Length == 0) throw new InvalidDataException("Missing overlays");
            foreach (var file in files) {
                var parts = Path.GetFileNameWithoutExtension(file).Split('_');
                int start = int.Parse(parts[1]), team = int.Parse(parts[2]), expected = int.Parse(parts[3]);
                int at = start + int.Parse(parts[4]);
                var ram = new byte[4194304];
                File.ReadAllBytes(file).CopyTo(ram, start);
                var reader = FormatterServices.GetUninitializedObject(type);
                Action<int> check = value => {
                    if ((int)locate.Invoke(reader, new object[]{ram, team}) != value)
                        throw new InvalidDataException(parts[0] + " expected " + value);
                };
                check(expected);
                // Redirect only one valid, aligned address inside the old search
                // window. Neither the cached nor the fresh locator may trust it.
                foreach(int offsetInCode in new[]{8,-0xbc,-0xac,-0x98,-0x88,-0x84}){
                    ram[at+offsetInCode]^=4;
                    check(-1);
                    ram[at+offsetInCode]^=4;
                    check(expected);
                }
                ram[at+136] = 0;
                check(-1);
                ram[at+136] = 2;
                Array.Copy(ram, at-0xbc, ram, 512-0xbc, 168+0xbc);
                foreach(int loc in new[]{-0xbc,-0xac,-0x98,-0x88}){
                    int dest=512+loc+4;
                    BitConverter.GetBytes(BitConverter.ToInt32(ram,dest)+512-at).CopyTo(ram,dest);
                }
                ram[at] = 0;
                check(expected);
                ram[523] = 255;
                check(-1);
            }
            Console.WriteLine("Compiled locator checks: " + files.Length);
            return;
        }
        var data = File.ReadAllBytes(args[1]);
        int offset = int.Parse(args[2]);
        bool alt = bool.Parse(args[3]);
        Func<string,object[],object> read = (name, values) => type.GetMethod(name, Hidden | BindingFlags.Static).Invoke(null, values);
        var parameters = new object[]{data, offset, alt};
        switch (args[0]) {
            case "Trainer4":
                Console.WriteLine("trainer4 " + string.Join(" ", (int[])read("Trainer4", new object[]{data, offset, bool.Parse(args[4]), alt})));
                break;
            case "Stats5":
                var record = (string)read("Records5", parameters);
                if (record.Split(' ').Length != 87) throw new InvalidDataException();
                Console.WriteLine((string)read("Stats5", parameters) + " " + record.Substring(8));
                break;
            case "Records4": Console.WriteLine(read("Records4", parameters)); break;
            case "RecordsDP": Console.WriteLine(read("RecordsDP", new object[]{data, offset})); break;
            default: throw new ArgumentException();
        }
    }
}
