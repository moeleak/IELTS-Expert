use std::error::Error;
use std::io::{self, ErrorKind};
use std::ops::Range;
use std::sync::{Arc, OnceLock};
use std::time::Duration;

use async_trait::async_trait;
use reqwest::header::{ACCEPT_ENCODING, CACHE_CONTROL, CONTENT_RANGE, RANGE};
use reqwest::redirect::{Attempt, Policy};
use reqwest::{Client, RequestBuilder, Response, StatusCode, Url};

use super::proxy::{self, ProxyResolver};
use crate::PackError;
use crate::error::system_message;

/// Reads from a web server. The tests replace it. Dropping a future ends its request.
#[async_trait]
pub(crate) trait HttpFetching: Send + Sync {
    /// Reads a part of a large file. If `total` is known, the file on the server must have this length. `progress` learns how much of the part has arrived.
    async fn fetch_range(
        &self,
        address: &str,
        range: Range<u64>,
        total: Option<u64>,
        progress: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<Vec<u8>, PackError>;

    /// Reads a small file and stops once it exceeds `limit` bytes.
    async fn fetch(&self, address: &str, limit: u64) -> Result<Vec<u8>, PackError>;
}

/// The longest pause without any data. A large file may take longer than this as a whole.
const TIMEOUT: Duration = Duration::from_secs(30);

const MAXIMUM_REDIRECTS: usize = 50;

/// The server names the length of its answer, so don't believe it without limits.
const MAXIMUM_RESERVE: u64 = 64 << 20;

/// All connections of the app. They judge the status as soon as the headers arrive, so that a server returning the whole file is stopped at once.
#[derive(uniffi::Object)]
pub struct HttpFetcher {
    app_version: String,
    proxies: Option<Arc<dyn ProxyResolver>>,
    pub(super) timeout: Duration,
    /// Created when it is needed, because it may read the certificates of the system.
    client: OnceLock<Result<Client, PackError>>,
}

#[uniffi::export]
impl HttpFetcher {
    /// Without a resolver it uses the proxies that the system had when the first request began.
    #[uniffi::constructor]
    pub fn new(app_version: String, proxies: Option<Arc<dyn ProxyResolver>>) -> Self {
        Self {
            app_version,
            proxies,
            timeout: TIMEOUT,
            client: OnceLock::new(),
        }
    }
}

impl HttpFetcher {
    fn client(&self) -> Result<&Client, PackError> {
        let client = self.client.get_or_init(|| {
            // Fails if the process has one already, which is as good.
            #[expect(deprecated, reason = "the alternative is much larger")]
            let _ = rustls::crypto::ring::default_provider().install_default();
            let builder = Client::builder()
                // GitHub rejects requests without a name.
                .user_agent(format!("IELTS-Expert/{}", self.app_version))
                .http1_only()
                .referer(false)
                .redirect(Policy::custom(|attempt: Attempt| {
                    if may_follow(attempt.previous(), attempt.url()) {
                        attempt.follow()
                    } else {
                        // The status of the redirect is the result.
                        attempt.stop()
                    }
                }));
            let builder = match &self.proxies {
                Some(resolver) => builder.proxy(proxy::from_app(resolver.clone())),
                None => builder,
            };
            builder.build().map_err(network_error)
        });
        client.as_ref().map_err(PackError::clone)
    }

    async fn perform(
        &self,
        request: RequestBuilder,
        limit: u64,
        check: impl FnOnce(&Response) -> Result<(), PackError>,
        progress: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<Vec<u8>, PackError> {
        let request = request.header(CACHE_CONTROL, "no-cache");
        let mut response = self.in_time(request.send()).await?;
        check(&response)?;
        let expected = response.content_length().unwrap_or(64 << 10).min(limit);
        let mut data = Vec::with_capacity(expected.min(MAXIMUM_RESERVE) as usize);
        while let Some(received) = self.in_time(response.chunk()).await? {
            data.extend_from_slice(&received);
            if data.len() as u64 > limit {
                return Err(PackError::Corrupted(
                    "the server returned too much data".into(),
                ));
            }
            progress(data.len() as u64);
        }
        Ok(data)
    }

    /// Stream a signed installer to disk without keeping the whole file in memory.
    pub(crate) async fn download_file(
        &self,
        address: &str,
        file: std::fs::File,
        size: u64,
        progress: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<(), PackError> {
        use tokio::io::AsyncWriteExt;
        let request = self
            .client()?
            .get(address)
            .header(ACCEPT_ENCODING, "identity");
        let mut response = self.in_time(request.send()).await?;
        if response.status() != StatusCode::OK {
            return Err(PackError::InstallerUnavailable);
        }
        if response
            .content_length()
            .is_some_and(|length| length != size)
        {
            return Err(PackError::InvalidInstaller);
        }
        let mut output = tokio::fs::File::from_std(file);
        let mut received = 0;
        while let Some(chunk) = self.in_time(response.chunk()).await? {
            received += chunk.len() as u64;
            if received > size {
                return Err(PackError::InvalidInstaller);
            }
            output.write_all(&chunk).await?;
            progress(received);
        }
        output.flush().await?;
        if received != size {
            return Err(PackError::InvalidInstaller);
        }
        Ok(())
    }

    async fn in_time<T>(
        &self,
        work: impl Future<Output = reqwest::Result<T>>,
    ) -> Result<T, PackError> {
        match tokio::time::timeout(self.timeout, work).await {
            Ok(result) => result.map_err(network_error),
            Err(_) => Err(PackError::Network(
                "the server didn’t answer in time".into(),
            )),
        }
    }
}

#[async_trait]
impl HttpFetching for HttpFetcher {
    async fn fetch_range(
        &self,
        address: &str,
        range: Range<u64>,
        total: Option<u64>,
        progress: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<Vec<u8>, PackError> {
        if range.is_empty() {
            return Ok(Vec::new());
        }
        let count = range.end - range.start;
        let last = range.end - 1;
        let request = self
            .client()?
            .get(address)
            .header(RANGE, format!("bytes={}-{last}", range.start))
            // Compressed transfers would make byte ranges meaningless.
            .header(ACCEPT_ENCODING, "identity");
        let check = |response: &Response| {
            let part = response.headers().get(CONTENT_RANGE);
            let part = part.and_then(|value| value.to_str().ok());
            check_part(response.status(), part, &range, total)
        };
        let data = self.perform(request, count, check, progress).await?;
        if data.len() as u64 == count {
            Ok(data)
        } else {
            Err(PackError::Network("the connection was interrupted".into()))
        }
    }

    async fn fetch(&self, address: &str, limit: u64) -> Result<Vec<u8>, PackError> {
        let check = |response: &Response| match response.status() {
            StatusCode::OK => Ok(()),
            status => Err(PackError::Http(status.as_u16())),
        };
        let request = self.client()?.get(address);
        self.perform(request, limit, check, &|_| {}).await
    }
}

/// Redirects must not lead from HTTPS to HTTP.
pub(super) fn may_follow(previous: &[Url], next: &Url) -> bool {
    let was_secure = previous.last().is_some_and(|url| url.scheme() == "https");
    previous.len() <= MAXIMUM_REDIRECTS && (!was_secure || next.scheme() == "https")
}

/// Only accepts "206 Partial Content" with exactly the part that was asked for.
pub(super) fn check_part(
    status: StatusCode,
    content_range: Option<&str>,
    range: &Range<u64>,
    total: Option<u64>,
) -> Result<(), PackError> {
    match status {
        StatusCode::PARTIAL_CONTENT => {}
        StatusCode::OK => return Err(PackError::RangeNotSupported),
        StatusCode::RANGE_NOT_SATISFIABLE => return Err(PackError::RemoteChanged),
        _ => return Err(PackError::Http(status.as_u16())),
    }
    match content_range.and_then(parse_content_range) {
        Some((first, last, length)) if first == range.start && last == range.end - 1 => {
            let has_changed = total.is_some() && length.is_some() && total != length;
            if has_changed {
                Err(PackError::RemoteChanged)
            } else {
                Ok(())
            }
        }
        _ => Err(PackError::RangeNotSupported),
    }
}

/// The first and the last byte and the length of the file, which may be unknown, from a header such as "bytes 0-63/3400000000".
fn parse_content_range(value: &str) -> Option<(u64, u64, Option<u64>)> {
    let (range, length) = value.strip_prefix("bytes ")?.split_once('/')?;
    let (first, last) = range.split_once('-')?;
    let length = match length {
        "*" => None,
        length => Some(length.parse().ok()?),
    };
    Some((first.parse().ok()?, last.parse().ok()?, length))
}

fn network_error(error: reqwest::Error) -> PackError {
    // The outer errors only say that the request failed.
    let mut cause: &dyn Error = &error;
    let mut is_lookup = false;
    while let Some(source) = cause.source() {
        cause = source;
        // The library that looks up the address has no type for this that others can use.
        is_lookup |= cause.to_string() == "dns error";
    }
    if is_lookup {
        return PackError::Network(
            "the server can’t be found, so there may be no internet connection".into(),
        );
    }
    // Some systems say this in English only, whatever the language of the app is.
    match cause.downcast_ref().map(io::Error::kind) {
        Some(
            ErrorKind::ConnectionRefused
            | ErrorKind::HostUnreachable
            | ErrorKind::NetworkUnreachable
            | ErrorKind::NetworkDown
            | ErrorKind::TimedOut,
        ) => PackError::Network("the server can’t be reached".into()),
        Some(
            ErrorKind::ConnectionReset | ErrorKind::ConnectionAborted | ErrorKind::UnexpectedEof,
        ) => PackError::Network("the connection was interrupted".into()),
        _ => PackError::Network(system_message(cause)),
    }
}
