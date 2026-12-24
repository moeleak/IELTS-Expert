//! A file server with HTTP Range support, which can also imitate a failing bucket. It understands requests to a proxy as well, whatever host they name.

use std::fs;
use std::io::{self, BufRead, BufReader, Write};
use std::net::{SocketAddr, TcpListener, TcpStream};
use std::path::PathBuf;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::Duration;

use crate::ffi::lock;

/// How the next requests fail. All faults except the status concern requests for a part of a file.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Fault {
    Status(u16),
    IgnoreRange,
    /// Closes the connection after half of the data.
    Truncate,
    Corrupt,
    WrongTotal,
    /// Answers with the part after the one that was asked for.
    WrongPart,
    /// Doesn't tell the length and sends more than was asked for.
    TooMuch,
    /// Says nothing more after half of the data until the client gives up.
    Stall,
    /// Sends ten pieces with a pause of 50 milliseconds before each.
    Slow,
}

#[derive(Debug, Clone)]
pub struct Request {
    pub target: String,
    /// The lines of the header after the first one.
    pub headers: Vec<String>,
}

impl Request {
    /// The value of a header, by its name in lower case.
    pub fn header(&self, name: &str) -> Option<&str> {
        self.headers.iter().find_map(|line| {
            let (key, value) = line.split_once(':')?;
            key.eq_ignore_ascii_case(name).then(|| value.trim())
        })
    }

    /// The first and the last byte of the part.
    pub fn range(&self) -> Option<(usize, usize)> {
        let range = self.header("range")?.strip_prefix("bytes=")?;
        let (first, last) = range.split_once('-')?;
        Some((first.parse().ok()?, last.parse().ok()?))
    }
}

pub struct RangeServer {
    address: SocketAddr,
    state: Arc<State>,
}

struct State {
    directory: PathBuf,
    /// The fault and how many requests it still concerns.
    fault: Mutex<Option<(Fault, usize)>>,
    requests: Mutex<Vec<Request>>,
    is_stopped: AtomicBool,
}

impl RangeServer {
    pub fn start(directory: PathBuf) -> Self {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let address = listener.local_addr().unwrap();
        let state = Arc::new(State {
            directory,
            fault: Mutex::default(),
            requests: Mutex::default(),
            is_stopped: AtomicBool::new(false),
        });
        thread::spawn({
            let state = state.clone();
            move || {
                for connection in listener.incoming().map_while(Result::ok) {
                    if state.is_stopped.load(Ordering::SeqCst) {
                        return;
                    }
                    let state = state.clone();
                    // Clients close connections whenever they like.
                    thread::spawn(move || state.serve(&connection));
                }
            }
        });
        Self { address, state }
    }

    /// The address of the folder, without a slash at its end.
    pub fn address(&self) -> String {
        format!("http://{}", self.address)
    }

    pub fn fail(&self, fault: Fault) {
        self.fail_times(fault, usize::MAX);
    }

    pub fn fail_times(&self, fault: Fault, count: usize) {
        *lock(&self.state.fault) = Some((fault, count));
    }

    pub fn recover(&self) {
        lock(&self.state.fault).take();
    }

    /// The requests received since the last call.
    pub fn requests(&self) -> Vec<Request> {
        std::mem::take(&mut lock(&self.state.requests))
    }
}

impl Drop for RangeServer {
    fn drop(&mut self) {
        self.state.is_stopped.store(true, Ordering::SeqCst);
        // Wakes the thread that waits for connections.
        let _ = TcpStream::connect(self.address);
    }
}

impl State {
    fn serve(&self, connection: &TcpStream) -> io::Result<()> {
        connection.set_nodelay(true)?;
        let mut reader = BufReader::new(connection);
        while let Some(request) = read_request(&mut reader)? {
            lock(&self.requests).push(request.clone());
            if !self.answer(&request, &mut { connection })? {
                break;
            }
        }
        Ok(())
    }

    fn take_fault(&self) -> Option<Fault> {
        let mut fault = lock(&self.fault);
        let (current, count) = fault.as_mut()?;
        *count = count.checked_sub(1)?;
        Some(*current)
    }

    /// Returns whether the connection can be used again.
    fn answer(&self, request: &Request, stream: &mut impl Write) -> io::Result<bool> {
        let fault = self.take_fault();
        if let Some(Fault::Status(status)) = fault {
            return reply(stream, status, "", b"");
        }
        // A proxy gets the whole address.
        let path = match request.target.strip_prefix("http://") {
            Some(address) => address.split_once('/').map_or("", |(_, path)| path),
            None => &request.target[1..],
        };
        if let Some(path) = path.strip_prefix("moved/") {
            return reply(stream, 302, &format!("Location: /{path}\r\n"), b"");
        }
        let Ok(content) = fs::read(self.directory.join(path)) else {
            return reply(stream, 404, "", b"");
        };
        let size = content.len();
        let Some((first, last)) = request
            .range()
            .filter(|_| fault != Some(Fault::IgnoreRange))
        else {
            return reply(stream, 200, "", &content);
        };
        if first >= size {
            return reply(
                stream,
                416,
                &format!("Content-Range: bytes */{size}\r\n"),
                b"",
            );
        }
        let last = last.min(size - 1);
        let mut body = content[first..=last].to_vec();
        let range = |first: usize, last: usize, total: usize| {
            format!("Content-Range: bytes {first}-{last}/{total}\r\n")
        };
        let mut part = range(first, last, size);
        match fault {
            Some(Fault::Corrupt) => body[0] ^= 0xFF,
            Some(Fault::WrongTotal) => part = range(first, last, size + 1),
            Some(Fault::WrongPart) => part = range(first + 1, last + 1, size),
            Some(Fault::TooMuch) => {
                let part = format!("{part}Connection: close\r\n");
                write!(stream, "HTTP/1.1 206 Partial\r\n{part}\r\n")?;
                body.push(0);
                stream.write_all(&body)?;
                return Ok(false);
            }
            Some(Fault::Truncate | Fault::Stall) => {
                head(stream, 206, &part, body.len())?;
                stream.write_all(&body[..body.len() / 2])?;
                if fault == Some(Fault::Truncate) {
                    return Ok(false);
                }
                // Until the client closes the connection, there is no other request.
                return Ok(true);
            }
            Some(Fault::Slow) => {
                head(stream, 206, &part, body.len())?;
                for piece in body.chunks(body.len().div_ceil(10)) {
                    thread::sleep(Duration::from_millis(50));
                    stream.write_all(piece)?;
                }
                return Ok(true);
            }
            _ => {}
        }
        reply(stream, 206, &part, &body)
    }
}

/// Finds nothing when the client has closed the connection.
fn read_request(reader: &mut impl BufRead) -> io::Result<Option<Request>> {
    let mut lines = Vec::new();
    loop {
        let mut line = String::new();
        if reader.read_line(&mut line)? == 0 {
            return Ok(None);
        }
        match line.trim_end() {
            "" => break,
            line => lines.push(line.to_owned()),
        }
    }
    let first = lines.remove(0);
    Ok(first.split(' ').nth(1).map(|target| Request {
        target: target.into(),
        headers: lines,
    }))
}

fn head(stream: &mut impl Write, status: u16, headers: &str, length: usize) -> io::Result<()> {
    write!(
        stream,
        "HTTP/1.1 {status} Status\r\n{headers}Content-Length: {length}\r\n\r\n"
    )
}

fn reply(stream: &mut impl Write, status: u16, headers: &str, body: &[u8]) -> io::Result<bool> {
    head(stream, status, headers, body.len())?;
    stream.write_all(body)?;
    Ok(true)
}
