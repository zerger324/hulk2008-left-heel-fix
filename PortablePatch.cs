using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;

public sealed class HeelEdit { public int Offset; public byte[] Before; public byte[] After; }
public sealed class HeelModel { public string Name; public uint Id; public string OriginalHash; public string FixedHash; public HeelEdit[] Edits; }
public static class HeelPatch {
    sealed class Change { public int Archive; public int Offset; public byte[] Before; public byte[] After; }
    static string Hash(byte[] data, int offset, int length) {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data, offset, length)).Replace("-", "").ToLowerInvariant();
    }
    static bool Equal(byte[] data, int offset, byte[] expected) {
        if (offset < 0 || offset > data.Length - expected.Length) return false;
        for (int i = 0; i < expected.Length; i++) if (data[offset+i] != expected[i]) return false;
        return true;
    }
    static void Closed() {
        var processes = Process.GetProcessesByName("Hulk");
        try {
            foreach (var process in processes) {
                // Process enumeration can retain terminated Windows process objects.
                // Never infer liveness from the name alone, and never whitelist PIDs.
                bool inert = true;
                for (int sample = 0; sample < 2; sample++) {
                    try {
                        process.Refresh();
                        if (process.Threads.Count != 0 || process.HandleCount != 0) inert = false;
                    } catch (Exception error) {
                        throw new IOException("Cannot verify Hulk.exe process state (PID " + process.Id + "). No files were changed.", error);
                    }
                }
                if (!inert) throw new IOException("Hulk.exe is running (PID " + process.Id + "). Close the game before install/restore.");
                // Zero threads AND zero handles in both fresh snapshots: non-executing
                // residue. Exclusive archive handles are still mandatory below.
            }
        } finally { foreach (var process in processes) process.Dispose(); }
    }
    static byte[] ReadAll(FileStream stream) {
        if (stream.Length > Int32.MaxValue) throw new IOException("Archive exceeds supported size.");
        var data = new byte[(int)stream.Length]; stream.Position = 0;
        for (int n = 0; n < data.Length;) { int got = stream.Read(data,n,data.Length-n); if (got == 0) throw new EndOfStreamException(); n += got; }
        return data;
    }
    static int U32(byte[] data, int offset) {
        if (offset < 0 || offset > data.Length-4) throw new IOException("Invalid archive bounds.");
        uint value = BitConverter.ToUInt32(data,offset);
        if (value > Int32.MaxValue) throw new IOException("Unsupported archive value."); return (int)value;
    }
    sealed class Entry { public uint Id; public int Offset; public int Length; public string Name; }
    static List<Entry> Directory(byte[] data) {
        int at = U32(data,0); int count = U32(data,at); at += 4;
        if (count > 32768) throw new IOException("Invalid archive directory.");
        var result = new List<Entry>();
        for (int i=0;i<count;i++) {
            int start=at; if (at > data.Length-12) throw new IOException("Truncated archive directory.");
            uint id=BitConverter.ToUInt32(data,at); int offset=U32(data,at+4), length=U32(data,at+8); at += 12;
            int name=at; while (at<data.Length && data[at]!=0 && at-name<512) at++;
            if (at>=data.Length || at-name>=512 || offset<4 || offset>U32(data,0)-length) throw new IOException("Invalid archive resource.");
            string text=Encoding.ASCII.GetString(data,name,at-name); at += 9;
            if (at>data.Length || at<=start) throw new IOException("Invalid archive directory trailer.");
            result.Add(new Entry { Id=id, Offset=offset, Length=length, Name=text });
        }
        return result;
    }
    static List<Entry> Locate(byte[] data, int archive, HeelModel[] models) {
        var entries=Directory(data); var hits=new List<Entry>();
        if (archive==0) {
            foreach (var entry in entries) foreach (var model in models)
                if (entry.Id==model.Id && entry.Name==model.Name) hits.Add(entry);
        } else {
            byte[] marker=Encoding.ASCII.GetBytes("Models\0");
            foreach (var entry in entries) {
                int end=entry.Offset+entry.Length;
                for (int at=entry.Offset;at<=end-11;at++) {
                    if (data[at]!=77 || !Equal(data,at,marker)) continue;
                    uint count=BitConverter.ToUInt32(data,at+7); if (count>4096) continue;
                    int cursor=at+11; bool valid=true; var candidates=new List<Entry>();
                    for (uint i=0;i<count;i++) {
                        if (cursor>end-12) { valid=false; break; }
                        uint id=BitConverter.ToUInt32(data,cursor); ulong length=BitConverter.ToUInt64(data,cursor+4); cursor+=12;
                        if (length>(ulong)(end-cursor)) { valid=false; break; }
                        foreach(var model in models) if(id==model.Id) candidates.Add(new Entry { Id=id, Offset=cursor, Length=(int)length, Name=entry.Name });
                        cursor+=(int)length;
                    }
                    if (valid) hits.AddRange(candidates);
                }
            }
        }
        foreach (var model in models) {
            int count=0; foreach(var hit in hits) if(hit.Id==model.Id) count++;
            if (count!=1) throw new IOException("Expected exactly one model instance: "+model.Name+"; found "+count);
        }
        return hits;
    }
    public static string Run(string action, string root, HeelModel[] models) {
        if (action!="status" && action!="install" && action!="restore") throw new ArgumentException("Invalid action.");
        root=Path.GetFullPath(root); string data=Path.Combine(root,"data");
        if(!File.Exists(Path.Combine(root,"Hulk.exe"))) throw new IOException("Selected folder does not contain Hulk.exe.");
        bool write=action!="status"; if(write) Closed();
        string[] names={"MODELS.ARC","DATASETS.ARC"}; var streams=new List<FileStream>(); var images=new List<byte[]>(); var changes=new List<Change>(); var report=new StringBuilder(); string backup=null;
        try {
            for(int a=0;a<2;a++) {
                streams.Add(new FileStream(Path.Combine(data,names[a]),FileMode.Open,write?FileAccess.ReadWrite:FileAccess.Read,write?FileShare.None:FileShare.Read));
                images.Add(ReadAll(streams[a]));
                foreach(var hit in Locate(images[a],a,models)) {
                    HeelModel model=null; foreach(var candidate in models) if(candidate.Id==hit.Id) model=candidate;
                    string hash=Hash(images[a],hit.Offset,hit.Length); bool original=hash==model.OriginalHash, fixedModel=hash==model.FixedHash;
                    if(!original && !fixedModel) throw new IOException("Unsupported or modified model: "+names[a]+" / "+model.Name+". No files were changed.");
                    report.AppendLine(names[a]+" / "+model.Name+": "+(fixedModel?"FIXED":"ORIGINAL"));
                    if(!write || (action=="install" && fixedModel) || (action=="restore" && original)) continue;
                    foreach(var edit in model.Edits) {
                        byte[] before=action=="install"?edit.Before:edit.After, after=action=="install"?edit.After:edit.Before;
                        if(edit.Offset<0 || edit.Offset>hit.Length-before.Length || before.Length!=after.Length || !Equal(images[a],hit.Offset+edit.Offset,before)) throw new IOException("Patch preimage mismatch.");
                        changes.Add(new Change { Archive=a, Offset=hit.Offset+edit.Offset, Before=before, After=after });
                        Buffer.BlockCopy(after,0,images[a],hit.Offset+edit.Offset,after.Length);
                    }
                    string expected=action=="install"?model.FixedHash:model.OriginalHash;
                    if(Hash(images[a],hit.Offset,hit.Length)!=expected) throw new IOException("Patch output model hash mismatch.");
                }
            }
            if(!write) return report.ToString()+"Read-only check completed.";
            if(changes.Count==0) return report.ToString()+"Nothing to change. Already in requested state.";
            Closed();
            // Both archives remain exclusively locked from validation through backup, writes and readback.
            backup=Path.Combine(root,"HulkLeftHeelPatch-Backups",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            System.IO.Directory.CreateDirectory(backup);
            for(int a=0;a<2;a++) {
                streams[a].Position=0;
                using(var copy=new FileStream(Path.Combine(backup,names[a]+".bak"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) { streams[a].CopyTo(copy); copy.Flush(true); }
                byte[] saved=File.ReadAllBytes(Path.Combine(backup,names[a]+".bak"));
                byte[] current=ReadAll(streams[a]);
                if(Hash(saved,0,saved.Length)!=Hash(current,0,current.Length)) throw new IOException("Backup verification failed.");
            }
            File.WriteAllText(Path.Combine(backup,"backup-info.txt"),"Hulk left heel patch 1.0.1\r\nAction: "+action+"\r\nGame: "+root+"\r\n"+report+"\r\nThese are complete pre-operation archives. Do not overwrite later mod changes with these backups. Prefer the patch Restore option.\r\n",Encoding.UTF8);
            Closed();
            try {
                foreach(var change in changes) {
                    var stream=streams[change.Archive]; var actual=new byte[change.Before.Length]; stream.Position=change.Offset;
                    if(stream.Read(actual,0,actual.Length)!=actual.Length || !Equal(actual,0,change.Before)) throw new IOException("Archive changed before write.");
                    stream.Position=change.Offset; stream.Write(change.After,0,change.After.Length);
                }
                foreach(var stream in streams) stream.Flush(true);
                for(int a=0;a<2;a++) { byte[] actual=ReadAll(streams[a]); if(Hash(actual,0,actual.Length)!=Hash(images[a],0,images[a].Length)) throw new IOException("Archive readback verification failed."); }
            } catch(Exception error) {
                try { for(int i=changes.Count-1;i>=0;i--) { var change=changes[i]; var stream=streams[change.Archive]; stream.Position=change.Offset; stream.Write(change.Before,0,change.Before.Length); } foreach(var stream in streams) stream.Flush(true); }
                catch(Exception rollback) { throw new IOException("Write failed AND rollback failed. Recover from backup: "+backup+"; "+rollback.Message,error); }
                throw new IOException("Write failed; original patch bytes restored. Backup: "+backup,error);
            }
            return report.ToString()+"SUCCESS: "+action+"; changed vertex records: "+changes.Count+"\r\nBackup: "+backup;
        } finally { foreach(var stream in streams) stream.Dispose(); }
    }
}
