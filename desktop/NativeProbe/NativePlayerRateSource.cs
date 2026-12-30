using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Diagnostics.Runtime;
using Microsoft.Win32.SafeHandles;

namespace Popcorn;

internal sealed record LayoutField(string Name,string Type,bool IsStatic);
internal sealed record LayoutProperty(string Name,string ReturnType,string DirectField);
internal sealed record LayoutType(string Name,IReadOnlyList<LayoutField> Fields,IReadOnlyList<LayoutProperty> Properties);
internal interface IPlaybackLayoutSource { LayoutType Type(string name); }

internal sealed class NativePlayerRateSource : IDisposable
{
    // DAC/metadata cold initialization is independent of the sampling cadence.
    // Keep it bounded without applying the shorter interactive-call budget.
    private const int DefaultDiscoveryTimeoutMs=8000;
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
    private readonly object gate=new();
    private PlayerRateBinding binding;
    private int pid,generation;
    private double retryAt;
    private bool discovering,disposed,restartRequired;
    private readonly Func<int,(PlayerRateBinding Binding,bool Unsupported)> locate;
    private readonly int discoveryTimeoutMs;

    internal NativePlayerRateSource():this(target=>{var found=Locate(target,out bool unsupported);return(found,unsupported);}) { }
    internal NativePlayerRateSource(Func<int,(PlayerRateBinding Binding,bool Unsupported)> locate,int discoveryTimeoutMs=DefaultDiscoveryTimeoutMs)
    {
        this.locate=locate??throw new ArgumentNullException(nameof(locate));
        if(discoveryTimeoutMs<1)throw new ArgumentOutOfRangeException(nameof(discoveryTimeoutMs));
        this.discoveryTimeoutMs=discoveryTimeoutMs;
    }

    internal double? Read(VideoWindow window)
    {
        uint selected=0;if(window!=null)GetWindowThreadProcessId(window.Handle,out selected);
        return ReadProcess(selected<=int.MaxValue ? (int)selected : 0);
    }
    internal PlayerPlaybackReading ReadPlayback(VideoWindow window)
    {
        uint selected=0;if(window!=null)GetWindowThreadProcessId(window.Handle,out selected);
        return ReadProcessPlayback(selected<=int.MaxValue ? (int)selected : 0);
    }
    internal PlayerPlaybackReading ReadProcessPlayback(int selected)
    {
        _=ReadProcess(selected);
        lock(gate)
        {
            return !disposed && pid==selected && binding!=null && binding.TryReadPlayback(out var sample) ? sample : null;
        }
    }
    internal double? ReadProcess(int selected)
    {
        lock(gate)
        {
            if(disposed)return null;
            if(restartRequired)throw new ProbeRestartException();
            if(pid!=selected){binding?.Dispose();binding=null;pid=selected;generation++;retryAt=0;}
            if(selected<1)return null;
            if(binding!=null)
            {
                try{if(binding.TryRead(out double rate))return rate;}
                catch(Exception error) when(error is not OutOfMemoryException){}
                // A missing native rate is not a broken playback binding. Keep
                // position/state reads alive and let the clock calibrate speed.
                return null;
            }
            if(!discovering && Monotonic.Now>=retryAt)
            {
                discovering=true;int target=pid,epoch=generation;
                _=Task.Run(()=>{
                    PlayerRateBinding found=null;bool unsupported=false,restart=false;
                    var operation=Task.Run(()=>locate(target));
                    try
                    {
                        ProbeOperation.Complete(()=>operation,discoveryTimeoutMs,CancellationToken.None);
                        var result=operation.GetAwaiter().GetResult();found=result.Binding;unsupported=result.Unsupported;
                    }
                    catch(ProbeRestartException)
                    {
                        restart=true;
                        _=operation.ContinueWith(done=>{if(done.Status==TaskStatus.RanToCompletion)done.Result.Binding?.Dispose();else _=done.Exception;},TaskScheduler.Default);
                    }
                    catch(OutOfMemoryException){restart=true;}
                    catch(Exception error) when(error is not OutOfMemoryException){}
                    lock(gate)
                    {
                        discovering=false;
                        if(restart && !disposed)restartRequired=true;
                        if(disposed || epoch!=generation){found?.Dispose();return;}
                        binding=found;retryAt=Monotonic.Now+(unsupported ? 60000 : 3000);
                    }
                });
            }
        }
        return null;
    }

    internal sealed record PlayerProfile(Guid Mvid,string AppHost,string ServicePlayer,string NativePlayer,string NativeType,
        string NativeHandle,string Position,string Duration,string State,string Disposed);

    // Resolve the playback shape from metadata, not from a version whitelist.
    // The same direct-field properties and native-field shape are accepted on
    // every compatible BaoMiHua build; ambiguity still reports unsupported.
    internal static PlayerProfile ResolveProfile(IPlaybackLayoutSource source)
    {
        var player=source.Type("Filmly.Playback.MediaPlayerKitPlayer");
        if(player==null)return null;
        string position=Direct(player,"Position","System.TimeSpan");
        string duration=Direct(player,"NaturalDuration","System.TimeSpan");
        string state=Direct(player,"PlaybackState","Windows.Media.Playback.MediaPlaybackState");
        if(position.Length==0 || duration.Length==0 || state.Length==0)return null;
        string disposed=Direct(player,"IsDisposed","System.Boolean");
        if(disposed.Length==0)disposed=Direct(player,"Disposed","System.Boolean");
        string nativePlayer="",nativeType="";
        foreach(var field in player.Fields)
        {
            if(field.IsStatic || !field.Type.StartsWith("a.",StringComparison.Ordinal))continue;
            var native=source.Type(field.Type);
            if(native==null || native.Fields.Count(item=>!item.IsStatic && item.Type=="System.IntPtr")!=1)continue;
            if(nativePlayer.Length>0)return null;
            nativePlayer=field.Name;nativeType=field.Type;
        }
        if(nativePlayer.Length==0)return null;
        var nativeTypeShape=source.Type(nativeType);
        var handle=nativeTypeShape.Fields.Where(item=>!item.IsStatic && item.Type=="System.IntPtr").Single();
        var service=source.Type("Filmly.Services.MediaPlayerKitService");
        if(service==null)return null;
        string servicePlayer=Unique(service,"Filmly.Playback.MediaPlayerKitPlayer");
        if(servicePlayer.Length==0)return null;
        var app=source.Type("Filmly.App");
        if(app==null)return null;
        string appHost=Direct(app,"Host","Microsoft.Extensions.Hosting.IHost");
        if(appHost.Length==0)appHost=Unique(app,"Microsoft.Extensions.Hosting.IHost");
        if(appHost.Length==0)return null;
        return new(Guid.Empty,appHost,servicePlayer,nativePlayer,nativeType,handle.Name,position,duration,state,disposed);
    }
    private static string Direct(LayoutType type,string property,string expected)
    {
        var item=type.Properties.FirstOrDefault(candidate=>candidate.Name==property);
        return item==null || item.DirectField.Length==0 || item.ReturnType!=expected ? "" : item.DirectField;
    }
    private static string Unique(LayoutType type,string fieldType)
    {
        var matches=type.Fields.Where(item=>!item.IsStatic && item.Type==fieldType).ToArray();
        return matches.Length==1 ? matches[0].Name : "";
    }
    internal static PlayerProfile ResolveProfile(string assemblyPath,out Guid mvid)
    {
        using var stream=File.OpenRead(assemblyPath);
        using var pe=new PEReader(stream);
        var metadata=pe.GetMetadataReader();
        mvid=metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
        return ResolveProfile(new MetadataLayoutSource(metadata,pe));
    }

    private const string DacHash="6F7A3520FB5A30D1C747E7D232B219C1C97A2270429DA7AA1F572AC2C60B28BE";
    private static ulong Offset(ClrObject value,string field)
    {
        var metadata=value.Type?.GetFieldByName(field) ?? throw new InvalidDataException("Player field unavailable.");
        return checked(metadata.GetAddress(value.Address)-value.Address);
    }
    private static PlayerRateBinding Locate(int pid,out bool unsupported)
    {
        unsupported=false;
        using var process=Process.GetProcessById(pid);
        long processCreated=process.StartTime.ToUniversalTime().ToFileTimeUtc();
        string directory=Path.GetDirectoryName(process.MainModule.FileName);
        // Field names belong to the installed artifact, never to a guessed
        // version. The live module MVID must match the file whose metadata
        // supplied this layout, so a swapped install falls back to SMTC.
        if(!process.ProcessName.Equals("BaoMiHua",StringComparison.OrdinalIgnoreCase)){unsupported=true;return null;}
        string assemblyPath=Path.Combine(directory,"BaoMiHua.dll");
        if(!File.Exists(assemblyPath)){unsupported=true;return null;}
        var profile=ResolveProfile(assemblyPath,out Guid fileMvid);
        if(profile==null){unsupported=true;return null;}
        // Use the application's pinned diagnostic image, never load or lock a
        // DLL from the player's installation. The app installer owns this file.
        string dacPath=Path.Combine(AppContext.BaseDirectory,"Baomihua.PlayerRate.Dac.dll");
        using var dac=new FileStream(dacPath,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(!Convert.ToHexString(SHA256.HashData(dac)).Equals(DacHash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid diagnostic cache image.");
        DataTarget target=DataTarget.AttachToProcess(pid,suspend:false);
        try
        {
            using var runtime=target.ClrVersions.Single().CreateRuntime(dacPath);
            var module=runtime.EnumerateModules().Single(item=>string.Equals(Path.GetFileName(item.Name),"BaoMiHua.dll",StringComparison.OrdinalIgnoreCase));
            if(!Path.GetFullPath(module.Name).Equals(Path.GetFullPath(assemblyPath),StringComparison.OrdinalIgnoreCase)){unsupported=true;return null;}
            if(module.MetadataLength is <1 or >16*1024*1024)return null;
            var metadata=new byte[(int)module.MetadataLength];
            if(target.DataReader.Read(module.MetadataAddress,metadata)!=metadata.Length)return null;
            using var providerMetadata=MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange(metadata));
            var reader=providerMetadata.GetMetadataReader();
            if(reader.GetGuid(reader.GetModuleDefinition().Mvid)!=fileMvid){unsupported=true;return null;}
            var nativeModule=target.EnumerateModules().Single(item=>string.Equals(Path.GetFileName(item.FileName),"playerkit.dll",StringComparison.OrdinalIgnoreCase));
            if(!Path.GetFullPath(nativeModule.FileName).Equals(Path.GetFullPath(Path.Combine(directory,"playerkit.dll")),StringComparison.OrdinalIgnoreCase))return null;
            ulong nativeMinimum=nativeModule.ImageBase,nativeMaximum=checked(nativeMinimum+(ulong)nativeModule.ImageSize);
            var appType=module.GetTypeByName("Filmly.App");
            if(appType==null)return null;
            var appHandle=runtime.EnumerateHandles().FirstOrDefault(handle=>handle.HandleKind==ClrHandleKind.RefCounted && handle.Object.Type?.MethodTable==appType.MethodTable);
            if(appHandle==null)return null;
            var app=appHandle.Object;var host=app.ReadObjectField(profile.AppHost);
            var provider=host.ReadObjectField("<Services>k__BackingField");var scope=provider.ReadObjectField("<Root>k__BackingField");
            var list=scope.ReadObjectField("_disposables");var itemsObject=list.ReadObjectField("_items");var items=itemsObject.AsArray();
            int count=list.ReadField<int>("_size");
            if(count is <1 or >4096 || count>items.Length)return null;
            var references=items.ReadValues<ulong>(0,count);
            if(references==null)return null;
            int chosen=-1;ClrObject selectedService=default,selectedPlayer=default,selectedNative=default;
            for(int i=0;i<references.Length;i++)
            {
                var service=runtime.Heap.GetObject(references[i]);
                if(service.Type?.Name!="Filmly.Services.MediaPlayerKitService")continue;
                var player=service.ReadObjectField(profile.ServicePlayer);
                if(player.IsNull || player.Type?.Name!="Filmly.Playback.MediaPlayerKitPlayer")continue;
                if(profile.Disposed.Length>0 && player.ReadField<bool>(profile.Disposed))continue;
                var native=player.ReadObjectField(profile.NativePlayer);if(native.IsNull || native.Type?.Name!=profile.NativeType)continue;
                if(chosen>=0)return null;
                chosen=i;selectedService=service;selectedPlayer=player;selectedNative=native;
            }
            if(chosen<0)return null;
            ulong[] offsets={Offset(app,profile.AppHost),Offset(host,"<Services>k__BackingField"),Offset(provider,"<Root>k__BackingField"),
                Offset(scope,"_disposables"),Offset(list,"_items"),items.Type.GetArrayElementAddress(items.Address,chosen)-items.Address,
                Offset(selectedService,profile.ServicePlayer),Offset(selectedPlayer,profile.NativePlayer),Offset(selectedNative,profile.NativeHandle)};
            ulong[] types={app.Type.MethodTable,host.Type.MethodTable,provider.Type.MethodTable,scope.Type.MethodTable,list.Type.MethodTable,
                itemsObject.Type.MethodTable,selectedService.Type.MethodTable,selectedPlayer.Type.MethodTable,selectedNative.Type.MethodTable};
            var result=new PlayerRateBinding(new ProcessMemory(pid,processCreated),appHandle.Address,offsets,types,7,
                profile.Disposed.Length>0 ? Offset(selectedPlayer,profile.Disposed) : 0,nativeMinimum,nativeMaximum,
                Offset(selectedPlayer,profile.Position),Offset(selectedPlayer,profile.Duration),Offset(selectedPlayer,profile.State));
            if(!result.ValidateGraph()){result.Dispose();return null;}
            return result;
        }
        finally{target?.Dispose();}
    }

    private sealed class MetadataLayoutSource : IPlaybackLayoutSource
    {
        private readonly MetadataReader metadata;
        private readonly PEReader image;
        private readonly Dictionary<string,LayoutType> cache=new();
        private readonly HashSet<string> missing=new();
        internal MetadataLayoutSource(MetadataReader metadata,PEReader image){this.metadata=metadata;this.image=image;}
        public LayoutType Type(string name)
        {
            lock(cache)
            {
                if(cache.TryGetValue(name,out var cached))return cached;
                if(missing.Contains(name))return null;
            }
            TypeDefinitionHandle handle=default;
            foreach(var candidate in metadata.TypeDefinitions)
            {
                var type=metadata.GetTypeDefinition(candidate);
                if(FullName(type)==name){handle=candidate;break;}
            }
            if(handle.IsNil){lock(cache)missing.Add(name);return null;}
            var definition=metadata.GetTypeDefinition(handle);
            var names=new SignatureNames();
            var fields=new List<LayoutField>();
            foreach(var fieldHandle in definition.GetFields())
            {
                var field=metadata.GetFieldDefinition(fieldHandle);
                fields.Add(new(metadata.GetString(field.Name),field.DecodeSignature<string,object>(names,null),(field.Attributes & FieldAttributes.Static)!=0));
            }
            var properties=new List<LayoutProperty>();
            foreach(var propertyHandle in definition.GetProperties())
            {
                var property=metadata.GetPropertyDefinition(propertyHandle);
                properties.Add(new(metadata.GetString(property.Name),property.DecodeSignature<string,object>(names,null).ReturnType,DirectField(property)));
            }
            var result=new LayoutType(name,fields,properties);
            lock(cache)cache[name]=result;
            return result;
        }
        private string DirectField(PropertyDefinition property)
        {
            var accessors=property.GetAccessors();
            if(accessors.Getter.IsNil)return "";
            var getter=metadata.GetMethodDefinition(accessors.Getter);
            if(getter.RelativeVirtualAddress==0)return "";
            var il=image.GetMethodBody(getter.RelativeVirtualAddress).GetILBytes();
            // "directly read field" properties compile to ldarg.0; ldfld; ret.
            if(il.Length!=7 || il[0]!=0x02 || il[1]!=0x7B || il[6]!=0x2A)return "";
            int token=BitConverter.ToInt32(il,2);
            if((token & unchecked((int)0xFF000000))!=0x04000000)return "";
            var field=metadata.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle(token & 0x00FFFFFF));
            return metadata.GetString(field.Name);
        }
        private string FullName(TypeDefinition type)
        {
            string space=metadata.GetString(type.Namespace),name=metadata.GetString(type.Name);
            return space.Length==0 ? name : space+"."+name;
        }
    }
    private sealed class SignatureNames : ISignatureTypeProvider<string,object>
    {
        public string GetArrayType(string element,ArrayShape shape)=>element+"[]";
        public string GetByReferenceType(string element)=>element+"&";
        public string GetFunctionPointerType(MethodSignature<string> signature)=>"fnptr";
        public string GetGenericInstantiation(string genericType,ImmutableArray<string> arguments)=>genericType+"<"+string.Join(",",arguments)+">";
        public string GetGenericMethodParameter(object context,int index)=>"!!"+index;
        public string GetGenericTypeParameter(object context,int index)=>"!"+index;
        public string GetModifiedType(string modifier,string unmodified,bool required)=>unmodified;
        public string GetPinnedType(string element)=>element;
        public string GetPointerType(string element)=>element+"*";
        public string GetPrimitiveType(PrimitiveTypeCode type)=>type switch
        {
            PrimitiveTypeCode.Boolean=>"System.Boolean",
            PrimitiveTypeCode.Char=>"System.Char",
            PrimitiveTypeCode.SByte=>"System.SByte",
            PrimitiveTypeCode.Byte=>"System.Byte",
            PrimitiveTypeCode.Int16=>"System.Int16",
            PrimitiveTypeCode.UInt16=>"System.UInt16",
            PrimitiveTypeCode.Int32=>"System.Int32",
            PrimitiveTypeCode.UInt32=>"System.UInt32",
            PrimitiveTypeCode.Int64=>"System.Int64",
            PrimitiveTypeCode.UInt64=>"System.UInt64",
            PrimitiveTypeCode.Single=>"System.Single",
            PrimitiveTypeCode.Double=>"System.Double",
            PrimitiveTypeCode.String=>"System.String",
            PrimitiveTypeCode.IntPtr=>"System.IntPtr",
            PrimitiveTypeCode.UIntPtr=>"System.UIntPtr",
            PrimitiveTypeCode.Object=>"System.Object",
            PrimitiveTypeCode.Void=>"System.Void",
            _=>type.ToString()
        };
        public string GetSZArrayType(string element)=>element+"[]";
        public string GetTypeFromDefinition(MetadataReader reader,TypeDefinitionHandle handle,byte rawTypeKind)=>
            GetTypeFromName(reader.GetTypeDefinition(handle).Namespace,reader.GetTypeDefinition(handle).Name,reader);
        public string GetTypeFromReference(MetadataReader reader,TypeReferenceHandle handle,byte rawTypeKind)=>
            GetTypeFromName(reader.GetTypeReference(handle).Namespace,reader.GetTypeReference(handle).Name,reader);
        public string GetTypeFromSpecification(MetadataReader reader,object context,TypeSpecificationHandle handle,byte rawTypeKind)=>
            reader.GetTypeSpecification(handle).DecodeSignature(this,context);
        private static string GetTypeFromName(StringHandle spaceHandle,StringHandle nameHandle,MetadataReader reader)
        {
            string space=reader.GetString(spaceHandle),name=reader.GetString(nameHandle);
            return space.Length==0 ? name : space+"."+name;
        }
    }

    private sealed class ProcessMemory : IPlayerRateMemory
    {
        [DllImport("kernel32.dll",SetLastError=true)] private static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool ReadProcessMemory(SafeProcessHandle process,IntPtr address,ref byte buffer,nuint count,out nuint read);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetProcessTimes(SafeProcessHandle process,out long created,out long exited,out long kernel,out long user);
        private readonly SafeProcessHandle process;
        internal ProcessMemory(int pid,long expectedCreation)
        {
            process=OpenProcess(0x1010,false,pid); // Read memory and query identity only.
            if(process.IsInvalid){process.Dispose();throw new Win32Exception(Marshal.GetLastWin32Error());}
            if(!GetProcessTimes(process,out long created,out _,out _,out _) || created!=expectedCreation)
            {process.Dispose();throw new InvalidDataException("Player process identity changed.");}
        }
        public bool Read(ulong address,Span<byte> destination)=>destination.IsEmpty ||
            ReadProcessMemory(process,(IntPtr)(long)address,ref MemoryMarshal.GetReference(destination),(nuint)destination.Length,out nuint read) && read==(nuint)destination.Length;
        public void Dispose()=>process.Dispose();
    }
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;generation++;binding?.Dispose();binding=null;}}
}
