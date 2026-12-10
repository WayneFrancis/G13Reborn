package io.github.waynefrancis.g13companion.locator;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.util.*;

/** Versioned, bounded local file. Only opened-menu observations belong here.
 * Scope identity is hashed; never store raw server addresses or account IDs.
 */
final class StoragePersistence {
    static final int MAX_FILES = 64;
    static final long MAX_BYTES = 16L*1024*1024;
    private static final int MAGIC = 0x47313353, VERSION = 1;
    private StoragePersistence() {}

    static String scope(String type, String identity, UUID player, String dimension) {
        if (!Set.of("local","remote").contains(type) || identity == null || identity.isBlank() ||
            identity.indexOf('\0') >= 0 || player == null || !id(dimension)) return null;
        try {
            byte[] key = (type+"\0"+identity+"\0"+player+"\0"+dimension).getBytes(StandardCharsets.UTF_8);
            return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(key));
        } catch (NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }
    static Path file(Path folder, String scope) {
        if (scope == null || !scope.matches("[0-9a-f]{64}")) throw new IllegalArgumentException("Invalid storage scope");
        return folder.resolve(scope+".bin");
    }
    private static boolean id(String value) {
        return value != null && value.length()<=256 && value.matches("[a-z0-9_.-]+:[a-z0-9_./-]+");
    }
    private static boolean cell(LocatorSearch.Cell p) {
        return p!=null && Math.abs((long)p.x())<=30_000_000L &&
            Math.abs((long)p.z())<=30_000_000L && Math.abs((long)p.y())<=30_000_000L;
    }
    private static boolean valid(StorageIndex.Entry e) {
        var l=e.location();
        if (!cell(l.first()) || !id(l.kind()) || e.observed()<=0 ||
            e.observed()>253402300799999L || e.counts().size()>1024) return false;
        String layout=l.layout();
        boolean vanilla=l.kind().startsWith("minecraft:");
        boolean soph=l.kind().startsWith("sophisticatedstorage:");
        if (!vanilla && !soph) return false;
        if (soph != layout.startsWith("sophisticated:")) return false;
        if (soph) layout=layout.substring("sophisticated:".length());
        boolean doubleChest=layout.matches("double:(north|south|east|west)");
        if (!doubleChest && !layout.matches("chest:(north|south|east|west)|barrel|shulker")) return false;
        if (soph && layout.equals("shulker")) return false;
        if (doubleChest != (l.second()!=null)) return false;
        if (doubleChest && (!cell(l.second()) || l.first().y()!=l.second().y() ||
            Math.abs((long)l.first().x()-l.second().x())+Math.abs((long)l.first().z()-l.second().z())!=1)) return false;
        for (var entry:e.counts().entrySet())
            if (!id(entry.getKey()) || entry.getValue()==null || entry.getValue()<=0 ||
                entry.getValue()>1024L*Integer.MAX_VALUE) return false;
        return true;
    }
    private static LocatorSearch.Cell readCell(DataInputStream in) throws IOException {
        return new LocatorSearch.Cell(in.readInt(),in.readInt(),in.readInt());
    }
    private static void writeCell(DataOutputStream out, LocatorSearch.Cell p) throws IOException {
        out.writeInt(p.x()); out.writeInt(p.y()); out.writeInt(p.z());
    }
    static List<StorageIndex.Entry> load(Path folder, String scope) throws IOException {
        Path path=file(folder,scope);
        if (!Files.exists(path,LinkOption.NOFOLLOW_LINKS)) return List.of();
        if (!Files.isRegularFile(path,LinkOption.NOFOLLOW_LINKS) || Files.size(path)>MAX_BYTES)
            throw new IOException("Invalid storage cache file");
        try (var in=new DataInputStream(new BufferedInputStream(Files.newInputStream(path)))) {
            if (in.readInt()!=MAGIC || in.readInt()!=VERSION || !in.readUTF().equals(scope))
                throw new IOException("Unknown cache format or wrong world scope");
            int size=in.readInt();
            if (size<0 || size>StorageIndex.CAPACITY) throw new IOException("Too many containers");
            List<StorageIndex.Entry> entries=new ArrayList<>(size);
            Set<LocatorSearch.Cell> occupied=new HashSet<>();
            for (int i=0;i<size;i++) {
                var first=readCell(in);
                var second=in.readBoolean()?readCell(in):null;
                String kind=in.readUTF(), layout=in.readUTF();
                long observed=in.readLong();
                int n=in.readInt();
                if (n<0 || n>1024) throw new IOException("Too many item identities");
                Map<String,Long> counts=new HashMap<>();
                for (int j=0;j<n;j++) {
                    String item=in.readUTF(); long amount=in.readLong();
                    if (counts.put(item,amount)!=null) throw new IOException("Duplicate item identity");
                }
                var entry=new StorageIndex.Entry(new StorageIndex.Location(first,second,kind,layout),Map.copyOf(counts),observed);
                if (!valid(entry) || !occupied.add(first) || (second!=null && !occupied.add(second)))
                    throw new IOException("Invalid or overlapping storage entry");
                entries.add(entry);
            }
            if (in.read()!=-1) throw new IOException("Unexpected data after cache");
            return List.copyOf(entries);
        } catch (IllegalArgumentException e) { throw new IOException("Invalid storage cache",e); }
    }
    static void save(Path folder, String scope, List<StorageIndex.Entry> entries) throws IOException {
        if (entries.size()>StorageIndex.CAPACITY) throw new IOException("Too many containers");
        Path path=file(folder,scope);
        Files.createDirectories(folder);
        if (!Files.exists(path,LinkOption.NOFOLLOW_LINKS)) {
            try (var files=Files.list(folder)) {
                if (files.filter(p->p.getFileName().toString().matches("[0-9a-f]{64}\\.bin")).limit(MAX_FILES).count()>=MAX_FILES)
                    throw new IOException("Storage cache scope limit reached");
            }
        } else if (!Files.isRegularFile(path,LinkOption.NOFOLLOW_LINKS)) {
            throw new IOException("Invalid storage cache destination");
        }
        Path temp=Files.createTempFile(folder,"storage-",".tmp");
        try {
            try (var out=new DataOutputStream(new BufferedOutputStream(new LimitedOutput(Files.newOutputStream(temp))))) {
                out.writeInt(MAGIC); out.writeInt(VERSION); out.writeUTF(scope); out.writeInt(entries.size());
                for (var e:entries) {
                    if (!valid(e)) throw new IOException("Invalid storage entry");
                    var l=e.location();
                    writeCell(out,l.first()); out.writeBoolean(l.second()!=null);
                    if (l.second()!=null) writeCell(out,l.second());
                    out.writeUTF(l.kind()); out.writeUTF(l.layout()); out.writeLong(e.observed());
                    out.writeInt(e.counts().size());
                    for (var item:e.counts().entrySet()) {
                        out.writeUTF(item.getKey()); out.writeLong(item.getValue());
                    }
                }
            }
            // Require atomic replacement. Keep the old file if unsupported.
            Files.move(temp,path,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
        } finally { Files.deleteIfExists(temp); }
    }
    static void clear(Path folder, String scope) throws IOException {
        Files.deleteIfExists(file(folder,scope));
    }
    private static final class LimitedOutput extends FilterOutputStream {
        private long written;
        LimitedOutput(OutputStream out) { super(out); }
        private void reserve(int count) throws IOException {
            if (count>MAX_BYTES-written) throw new IOException("Storage cache exceeds size limit");
            written+=count;
        }
        @Override public void write(int b) throws IOException { reserve(1); out.write(b); }
        @Override public void write(byte[] b,int off,int len) throws IOException { reserve(len); out.write(b,off,len); }
    }
}
