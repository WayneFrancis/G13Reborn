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
        try (var restarted = new LocalActionServer(() -> new CompletableFuture<>())) {
            check(!oldToken.equals(restarted.token()), "Token rotates");
            check(request(restarted, "GET", oldToken, "").startsWith("HTTP/1.1 401"), "Old token invalid");
            check(request(restarted, "GET", restarted.token(), "").startsWith("HTTP/1.1 503"), "Snapshot deadline");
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
