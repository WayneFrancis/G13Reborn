package io.github.waynefrancis.g13companion;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Supplier;
import java.util.function.BiFunction;

/** Single-request, bounded, loopback-only HTTP subset for protocol v1. No game API calls here. */
final class LocalActionServer implements AutoCloseable {
    static final int MAX_BYTES = 2 * 1024 * 1024;
    private final ServerSocket listener;
    private final String token;
    private final Supplier<CompletableFuture<byte[]>> snapshot;
    private final BiFunction<String, Long, byte[]> telemetry;
    private final BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> rebind, joystickSave, joystickActivation;
    private final ScheduledExecutorService deadlines;
    private final Thread worker;
    private volatile boolean closed;
    private Socket active;

    LocalActionServer(Supplier<CompletableFuture<byte[]>> snapshot) throws IOException {
        this(snapshot, null);
    }

    LocalActionServer(Supplier<CompletableFuture<byte[]>> snapshot,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> rebind) throws IOException {
        this(snapshot, rebind, null);
    }

    LocalActionServer(Supplier<CompletableFuture<byte[]>> snapshot,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> rebind,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> joystickSave) throws IOException {
        this(snapshot, rebind, joystickSave, null);
    }

    LocalActionServer(Supplier<CompletableFuture<byte[]>> snapshot,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> rebind,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> joystickSave,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> joystickActivation) throws IOException {
        this(snapshot, rebind, joystickSave, joystickActivation, null);
    }

    LocalActionServer(Supplier<CompletableFuture<byte[]>> snapshot,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> rebind,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> joystickSave,
                      BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> joystickActivation,
                      BiFunction<String, Long, byte[]> telemetry) throws IOException {
        this.snapshot = Objects.requireNonNull(snapshot);
        this.telemetry = telemetry;
        this.rebind = rebind;
        this.joystickSave = joystickSave;
        this.joystickActivation = joystickActivation;
        byte[] secret = new byte[32];
        new SecureRandom().nextBytes(secret);
        token = HexFormat.of().formatHex(secret);
        Arrays.fill(secret, (byte) 0);
        listener = new ServerSocket();
        try {
            // Let the OS choose an available port; no fixed-port collision or discovery.
            listener.bind(new InetSocketAddress(InetAddress.getByName("127.0.0.1"), 0), 4);
        } catch (IOException e) {
            listener.close();
            throw e;
        }
        deadlines = Executors.newSingleThreadScheduledExecutor(r -> {
            Thread t = new Thread(r, "G13 companion deadline"); t.setDaemon(true); return t;
        });
        worker = new Thread(this::serve, "G13 companion loopback");
        worker.setDaemon(true);
        worker.start();
    }

    int port() { return listener.getLocalPort(); }
    String token() { return token; }
    boolean running() { return !closed && !listener.isClosed() && worker.isAlive(); }

    private void serve() {
        try {
            while (!closed) {
                try (Socket socket = listener.accept()) {
                    synchronized (this) {
                        if (closed) return;
                        active = socket;
                    }
                    ScheduledFuture<?> deadline = null;
                    try {
                        // Absolute lifetime bound, including slow headers and blocked writes.
                        deadline = deadlines.schedule(() -> closeQuietly(socket), 4, TimeUnit.SECONDS);
                        socket.setSoTimeout(2000);
                        handle(socket);
                    } catch (IOException | RuntimeException ignored) {
                        // Never log raw headers, token or untrusted request content.
                    } finally {
                        if (deadline != null) deadline.cancel(false);
                        synchronized (this) { if (active == socket) active = null; }
                    }
                }
            }
        } catch (IOException ignored) {
            // Listener closed or unavailable. UI checks running() and permits restart.
        } finally { close(); }
    }

    private void handle(Socket socket) throws IOException {
        if (!socket.getInetAddress().isLoopbackAddress()) return;
        InputStream in = new BufferedInputStream(socket.getInputStream());
        OutputStream out = socket.getOutputStream();
        byte[] header = readHeader(in);
        if (header == null) { respond(out, 400, "Bad Request", new byte[0]); return; }
        String[] lines = new String(header, StandardCharsets.US_ASCII).split("\r\n");
        boolean joystick = lines.length > 0 && lines[0].equals("POST /v1/joystick-bindings HTTP/1.1") && joystickSave != null;
        boolean activation = lines.length > 0 && lines[0].equals("POST /v1/joystick-activation HTTP/1.1") && joystickActivation != null;
        boolean edit = activation || joystick || (lines.length > 0 && lines[0].equals("POST /v1/rebind HTTP/1.1") && rebind != null);
        var dropRoute = java.util.regex.Pattern.compile(
            "GET /v1/drop-telemetry\\?stream=([0-9a-f-]{0,36})&after=([0-9]{1,18}) HTTP/1\\.1")
            .matcher(lines.length == 0 ? "" : lines[0]);
        boolean drops = telemetry != null && dropRoute.matches();
        if (lines.length == 0 || (!edit && !drops && !lines[0].equals("GET /v1/actions HTTP/1.1"))) {
            respond(out, 404, "Not Found", new byte[0]); return;
        }
        Map<String,String> fields = new HashMap<>();
        for (int i = 1; i < lines.length; i++) {
            int colon = lines[i].indexOf(':');
            if (colon <= 0 || !lines[i].substring(0, colon).matches("[A-Za-z0-9-]+") ||
                fields.putIfAbsent(lines[i].substring(0, colon).toLowerCase(Locale.ROOT),
                    lines[i].substring(colon + 1).trim()) != null) {
                respond(out, 400, "Bad Request", new byte[0]); return;
            }
        }
        if (!("127.0.0.1:" + port()).equals(fields.get("host")) ||
            fields.containsKey("origin") || fields.containsKey("transfer-encoding") ||
            (!edit && fields.containsKey("content-length") && !"0".equals(fields.get("content-length")))) {
            respond(out, 403, "Forbidden", new byte[0]); return;
        }
        byte[] actual = fields.getOrDefault("authorization", "").getBytes(StandardCharsets.US_ASCII);
        byte[] expected = ("Bearer " + token).getBytes(StandardCharsets.US_ASCII);
        if (!MessageDigest.isEqual(expected, actual)) {
            respond(out, 401, "Unauthorized", new byte[0]); return;
        }
        if (closed) return;
        if (edit) {
            handleEdit(in, out, fields, activation ? joystickActivation : joystick ? joystickSave : rebind,
                activation ? 160 : joystick ? 65792 : 4096);
            return;
        }
        if (drops) {
            // No game-thread wait; keep the activation heartbeat listener free.
            try {
                byte[] body = telemetry.apply(dropRoute.group(1), Long.parseLong(dropRoute.group(2)));
                if (body == null || body.length > MAX_BYTES) throw new IllegalStateException("Invalid telemetry");
                if (!closed) respond(out, 200, "OK", body);
            } catch (RuntimeException e) { if (!closed) respond(out, 503, "Service Unavailable", new byte[0]); }
            return;
        }
        CompletableFuture<byte[]> future = null;
        try {
            future = snapshot.get();
            byte[] body = future.get(2, TimeUnit.SECONDS);
            if (body == null || body.length > MAX_BYTES) throw new IllegalStateException("Invalid snapshot");
            if (!closed) respond(out, 200, "OK", body);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        } catch (ExecutionException | TimeoutException | RuntimeException e) {
            if (!closed) respond(out, 503, "Service Unavailable", new byte[0]);
        } finally { if (future != null) future.cancel(false); }
    }

    private void handleEdit(InputStream in, OutputStream out, Map<String,String> fields,
                            BiFunction<LocalActionServer, byte[], CompletableFuture<Integer>> handler, int max) throws IOException {
        String type = fields.getOrDefault("content-type", "");
        String length = fields.getOrDefault("content-length", "");
        if (!type.equalsIgnoreCase("text/plain; charset=utf-8") || !length.matches("[1-9][0-9]{0,4}")) {
            respond(out, 400, "Bad Request", new byte[0]); return;
        }
        int count = Integer.parseInt(length);
        if (count > max) { respond(out, 413, "Payload Too Large", new byte[0]); return; }
        byte[] body = in.readNBytes(count);
        if (body.length != count || closed) return;
        CompletableFuture<Integer> future = null;
        try {
            future = handler.apply(this, body);
            int code = future.get(2, TimeUnit.SECONDS);
            if (!closed) {
                String reason = switch (code) {
                    case 200 -> "OK";
                    case 400 -> "Bad Request";
                    case 403 -> "Forbidden";
                    case 409 -> "Conflict";
                    default -> "Service Unavailable";
                };
                respond(out, code, reason, code == 200
                    ? "{\"status\":\"applied\"}".getBytes(StandardCharsets.UTF_8) : new byte[0]);
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        } catch (ExecutionException | TimeoutException | RuntimeException e) {
            if (!closed) respond(out, 503, "Service Unavailable", new byte[0]);
        } finally { if (future != null) future.cancel(false); }
    }

    private static byte[] readHeader(InputStream in) throws IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        int tail = 0;
        while (bytes.size() < 8192) {
            int b = in.read();
            if (b < 0 || (b < 32 && b != 13 && b != 10 && b != 9) || b > 126) return null;
            bytes.write(b);
            tail = (tail << 8) | b;
            if (tail == 0x0d0a0d0a) return bytes.toByteArray();
        }
        return null;
    }

    private static void respond(OutputStream out, int status, String reason, byte[] body) throws IOException {
        out.write(("HTTP/1.1 " + status + " " + reason + "\r\nContent-Type: application/json\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\nContent-Length: " + body.length +
            "\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
        out.write(body);
        out.flush();
    }

    private static void closeQuietly(Closeable resource) {
        try { resource.close(); } catch (IOException ignored) {}
    }

    @Override public synchronized void close() {
        if (closed) return;
        closed = true;
        closeQuietly(listener);
        if (active != null) closeQuietly(active);
        deadlines.shutdownNow();
        worker.interrupt();
    }
}
