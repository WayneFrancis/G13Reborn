package io.github.waynefrancis.g13companion;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicInteger;

public final class LocalActionServerSmoke {
    public static void main(String[] args) throws Exception {
        var calls = new AtomicInteger();
        String oldToken;
        try (var server = new LocalActionServer(() -> {
            calls.incrementAndGet();
            return CompletableFuture.completedFuture("{\"protocol\":1}".getBytes(StandardCharsets.UTF_8));
        })) {
            oldToken = server.token();
            check(server.port() >= 1024 && oldToken.matches("[0-9a-f]{64}"), "Generated port and token");
            check(request(server, "GET", oldToken, "").startsWith("HTTP/1.1 200"), "Authenticated read");
            check(request(server, "GET", "bad", "").startsWith("HTTP/1.1 401"), "Invalid token rejected");
            check(request(server, "GET", oldToken, "Origin: http://example.invalid\r\n").startsWith("HTTP/1.1 403"), "Browser origin rejected");
            check(request(server, "GET", oldToken, "Host: another.invalid\r\n").startsWith("HTTP/1.1 400"), "Duplicate header rejected");
            check(request(server, "POST", oldToken, "").startsWith("HTTP/1.1 404"), "Mutation method rejected");
            check(request(server, "GET", oldToken, "Content-Length: 1\r\n").startsWith("HTTP/1.1 403"), "Request body rejected");
            check(calls.get() == 1, "Only authorized read reaches snapshot provider");
            server.close();
            check(!server.running(), "Explicit stop closes listener");
        }
        var rebindCalls = new AtomicInteger();
        try (var editable = new LocalActionServer(() -> CompletableFuture.completedFuture(new byte[0]), (session, bytes) -> {
            rebindCalls.incrementAndGet();
            try { RebindRequest.parse(bytes); return CompletableFuture.completedFuture(200); }
            catch (IllegalArgumentException e) { return CompletableFuture.completedFuture(400); }
        })) {
            String valid = "key.inventory\nkey.keyboard.e\nkey.keyboard.f13";
            check(post(editable, "bad", valid).startsWith("HTTP/1.1 401"), "Unauthenticated edit rejected");
            check(post(editable, editable.token(), valid).startsWith("HTTP/1.1 200"), "Authenticated rebind route");
            check(post(editable, editable.token(), "key.inventory\nkey.keyboard.e\nkey.mouse.left").startsWith("HTTP/1.1 400"), "Unsupported input rejected");
            check(post(editable, editable.token(), valid + "\nextra").startsWith("HTTP/1.1 400"), "Extra fields rejected");
            check(rebindCalls.get() == 3, "Unauthorized edit never reaches handler");
        }
        try (var restarted = new LocalActionServer(() -> new CompletableFuture<>())) {
            check(!oldToken.equals(restarted.token()), "Token rotates");
            check(request(restarted, "GET", oldToken, "").startsWith("HTTP/1.1 401"), "Old token invalid");
            check(request(restarted, "GET", restarted.token(), "").startsWith("HTTP/1.1 503"), "Snapshot deadline");
        }
    }
    private static String post(LocalActionServer server, String token, String body) throws IOException {
        try (var socket = new Socket("127.0.0.1", server.port())) {
            socket.setSoTimeout(6000);
            byte[] bytes = body.getBytes(StandardCharsets.UTF_8);
            socket.getOutputStream().write(("POST /v1/rebind HTTP/1.1\r\nHost: 127.0.0.1:" + server.port() +
                "\r\nAuthorization: Bearer " + token + "\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " +
                bytes.length + "\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
            socket.getOutputStream().write(bytes);
            return new String(socket.getInputStream().readAllBytes(), StandardCharsets.UTF_8);
        }
    }
    private static String request(LocalActionServer server, String method, String token, String extra) throws IOException {
        try (var socket = new Socket("127.0.0.1", server.port())) {
            socket.setSoTimeout(6000);
            socket.getOutputStream().write((method + " /v1/actions HTTP/1.1\r\nHost: 127.0.0.1:" + server.port() +
                "\r\nAuthorization: Bearer " + token + "\r\n" + extra + "\r\n").getBytes(StandardCharsets.US_ASCII));
            return new String(socket.getInputStream().readAllBytes(), StandardCharsets.UTF_8);
        }
    }
    private static void check(boolean ok, String label) {
        if (!ok) throw new AssertionError(label);
        System.out.println("PASS: " + label);
    }
}
