package com.mintserver.imagerotate.util;

import com.loohp.imageframe.ImageFrame;
import com.loohp.imageframe.objectholders.URLImageMap;

import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URI;
import java.net.URL;
import java.net.URLConnection;
import java.util.Locale;

public final class UrlValidator {
    private UrlValidator() {
    }

    public static void validateForMap(String rawUrl, URLImageMap imageMap, int connectTimeoutMs, int readTimeoutMs) throws Exception {
        String normalizedUrl = rawUrl == null ? "" : rawUrl.trim();
        URI uri = URI.create(normalizedUrl);
        String scheme = uri.getScheme();
        if (scheme == null || !(scheme.equalsIgnoreCase("http") || scheme.equalsIgnoreCase("https")) || uri.getHost() == null) {
            throw new IllegalArgumentException("有効なHTTP/HTTPS画像URLを指定してください。");
        }
        if (!ImageFrame.isURLAllowed(normalizedUrl)) {
            throw new IllegalArgumentException("このURLはImageFrameのURL制限設定で許可されていません。");
        }

        URL url = uri.toURL();
        URLConnection connection = url.openConnection();
        connection.setConnectTimeout(Math.max(1000, connectTimeoutMs));
        connection.setReadTimeout(Math.max(1000, readTimeoutMs));
        connection.setRequestProperty("User-Agent", "ImageRotate/1.0.0");

        String contentType;
        long contentLength;
        if (connection instanceof HttpURLConnection http) {
            http.setInstanceFollowRedirects(true);
            http.setRequestMethod("GET");
            int status = http.getResponseCode();
            if (status < 200 || status >= 400) {
                http.disconnect();
                throw new IllegalArgumentException("画像URLへの接続に失敗しました (HTTP " + status + ")。");
            }
            contentType = http.getContentType();
            contentLength = http.getContentLengthLong();
            try (InputStream stream = http.getInputStream()) {
                // Headers have been checked. The ImageFrame loader performs the actual image read.
            } finally {
                http.disconnect();
            }
        } else {
            connection.connect();
            contentType = connection.getContentType();
            contentLength = connection.getContentLengthLong();
        }

        if (contentLength > 0 && ImageFrame.maxImageFileSize > 0 && contentLength > ImageFrame.maxImageFileSize) {
            throw new IllegalArgumentException("画像ファイルがImageFrameの最大サイズ設定を超えています。");
        }

        if (contentType == null || contentType.isBlank()
                || contentType.equalsIgnoreCase("application/octet-stream")) {
            String guessedType = URLConnection.guessContentTypeFromName(uri.getPath());
            if (guessedType != null) {
                contentType = guessedType;
            }
        }
        if (contentType == null || !contentType.toLowerCase(Locale.ROOT).startsWith("image/")) {
            throw new IllegalArgumentException("画像形式を確認できませんでした。画像URLを指定してください。返却形式: "
                    + (contentType == null ? "不明" : contentType));
        }
        boolean isGif = contentType.toLowerCase(Locale.ROOT).startsWith("image/gif");
        if (imageMap.requiresAnimationService() != isGif) {
            throw new IllegalArgumentException(imageMap.requiresAnimationService()
                    ? "この画像マップはGIF専用です。GIF形式のURLを指定してください。"
                    : "この画像マップは静止画用です。GIF以外の画像URLを指定してください。");
        }
    }

    public static void validateSyntax(String rawUrl) {
        String normalizedUrl = rawUrl == null ? "" : rawUrl.trim();
        URI uri = URI.create(normalizedUrl);
        String scheme = uri.getScheme();
        if (scheme == null || !(scheme.equalsIgnoreCase("http") || scheme.equalsIgnoreCase("https")) || uri.getHost() == null) {
            throw new IllegalArgumentException("有効なHTTP/HTTPS画像URLを指定してください。");
        }
        if (!ImageFrame.isURLAllowed(normalizedUrl)) {
            throw new IllegalArgumentException("このURLはImageFrameのURL制限設定で許可されていません。");
        }
    }
}
