//! A minimal HTTP/1.1 client for the desktop backend on the loopback address: the app only
//! asks `/healthz` and posts `/api/backend/stop`, so it needs no HTTP library.

use std::io::{Read, Write};
use std::net::{SocketAddr, TcpStream};
use std::time::Duration;

/// The `127.0.0.1:<port>` of a backend URL such as `http://127.0.0.1:52114`; nothing else.
pub fn loopback_address(url: &str) -> Option<SocketAddr> {
    let rest = url.strip_prefix("http://")?.trim_end_matches('/');
    let address: SocketAddr = rest.parse().ok()?;
    address.ip().is_loopback().then_some(address)
}

/// Sends one request and returns the status code, or `None` when the backend does not answer.
pub fn request(url: &str, method: &str, path: &str, headers: &[(&str, &str)], timeout: Duration) -> Option<u16> {
    let address = loopback_address(url)?;
    let mut stream = TcpStream::connect_timeout(&address, timeout).ok()?;
    stream.set_read_timeout(Some(timeout)).ok()?;
    stream.set_write_timeout(Some(timeout)).ok()?;
    let mut text = format!(
        "{method} {path} HTTP/1.1\r\nHost: 127.0.0.1:{}\r\nConnection: close\r\nContent-Length: 0\r\n",
        address.port()
    );
    for (name, value) in headers {
        text.push_str(&format!("{name}: {value}\r\n"));
    }
    text.push_str("\r\n");
    stream.write_all(text.as_bytes()).ok()?;
    let mut head = [0u8; 64];
    let read = stream.read(&mut head).ok()?;
    status_of(&head[..read])
}

/// The status code of a response's first line, e.g. `HTTP/1.1 202 Accepted`.
pub fn status_of(head: &[u8]) -> Option<u16> {
    let line = std::str::from_utf8(head).ok()?.lines().next()?;
    let mut parts = line.split(' ');
    parts.next().filter(|v| v.starts_with("HTTP/"))?;
    parts.next()?.parse().ok()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;

    #[test]
    fn loopback_address_when_the_url_is_loopback_should_parse_it() {
        assert_eq!(loopback_address("http://127.0.0.1:52114"), Some("127.0.0.1:52114".parse().unwrap()));
    }

    #[test]
    fn loopback_address_when_the_url_is_remote_or_https_should_refuse_it() {
        assert_eq!(loopback_address("http://10.0.0.5:80"), None);
        assert_eq!(loopback_address("https://127.0.0.1:443"), None);
        assert_eq!(loopback_address("http://example.com:80"), None);
    }

    #[test]
    fn status_of_when_the_head_is_a_response_should_read_the_code() {
        assert_eq!(status_of(b"HTTP/1.1 202 Accepted\r\n"), Some(202));
        assert_eq!(status_of(b"garbage"), None);
    }

    #[test]
    fn request_when_a_server_answers_should_send_the_headers_and_return_the_status() {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let url = format!("http://{}", listener.local_addr().unwrap());
        let server = std::thread::spawn(move || {
            let (mut stream, _) = listener.accept().unwrap();
            let mut buffer = [0u8; 1024];
            let read = stream.read(&mut buffer).unwrap();
            stream.write_all(b"HTTP/1.1 202 Accepted\r\nContent-Length: 0\r\n\r\n").unwrap();
            String::from_utf8_lossy(&buffer[..read]).to_string()
        });

        let status = request(
            &url,
            "POST",
            "/api/backend/stop",
            &[("X-Factory-Request", "1")],
            Duration::from_secs(5),
        );

        assert_eq!(status, Some(202));
        let sent = server.join().unwrap();
        assert!(sent.starts_with("POST /api/backend/stop HTTP/1.1\r\n"));
        assert!(sent.contains("X-Factory-Request: 1\r\n"));
    }

    #[test]
    fn request_when_nothing_listens_should_be_none() {
        let port = TcpListener::bind("127.0.0.1:0").unwrap().local_addr().unwrap().port();
        assert_eq!(
            request(
                &format!("http://127.0.0.1:{port}"),
                "GET",
                "/healthz",
                &[],
                Duration::from_millis(500)
            ),
            None
        );
    }
}
