use std::fs;
use std::net::TcpListener;
use std::sync::{Arc, Mutex};
use std::time::Duration;

use reqwest::{StatusCode, Url};

use crate::PackError;
use crate::ffi::{call, lock};
use crate::source::http::{HttpFetcher, HttpFetching, check_part, may_follow};
use crate::source::proxy::ProxyResolver;
use crate::testing::{Bucket, Fault, media};

async fn fetch(fetcher: &HttpFetcher, address: &str) -> Result<Vec<u8>, PackError> {
    fetcher.fetch_range(address, 10..2010, None, &|_| {}).await
}

fn impatient() -> HttpFetcher {
    let mut fetcher = Arc::into_inner(Bucket::fetcher()).unwrap();
    fetcher.timeout = Duration::from_millis(200);
    fetcher
}

#[tokio::test]
async fn requests_name_the_app_and_refuse_caches_and_compression() {
    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let address = format!("{}/a", bucket.server.address());
    let part = fetch(&bucket.fetcher, &address).await.unwrap();
    assert_eq!(part, media(1, 5000)[10..2010]);
    let small = bucket.fetcher.fetch(&address, 5000).await.unwrap();
    assert_eq!(small, media(1, 5000));

    let requests = bucket.server.requests();
    assert_eq!(requests[0].range(), Some((10, 2009)));
    assert_eq!(requests[0].header("accept-encoding"), Some("identity"));
    assert_eq!(requests[1].header("range"), None);
    assert_eq!(requests[1].header("accept-encoding"), None);
    for request in requests {
        assert_eq!(request.header("user-agent"), Some("IELTS-Expert/1.0.0"));
        assert_eq!(request.header("cache-control"), Some("no-cache"));
    }
}

#[tokio::test]
async fn an_empty_part_needs_no_request() {
    let bucket = Bucket::new();
    let address = bucket.server.address();
    let part = bucket.fetcher.fetch_range(&address, 5..5, None, &|_| {});
    assert_eq!(part.await, Ok(vec![]));
    assert!(bucket.server.requests().is_empty());
}

#[tokio::test]
async fn wrong_answers_are_refused() {
    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let address = format!("{}/a", bucket.server.address());
    bucket.server.fail(Fault::TooMuch);
    let too_much = PackError::Corrupted("the server returned too much data".into());
    assert_eq!(
        fetch(&bucket.fetcher, &address).await,
        Err(too_much.clone())
    );
    bucket.server.recover();
    assert_eq!(bucket.fetcher.fetch(&address, 4999).await, Err(too_much));
    let missing = format!("{}/missing", bucket.server.address());
    let result = bucket.fetcher.fetch(&missing, 100).await;
    assert_eq!(result, Err(PackError::Http(404)));
    // The file has become shorter.
    let beyond = bucket
        .fetcher
        .fetch_range(&address, 6000..6010, Some(7000), &|_| {});
    assert_eq!(beyond.await, Err(PackError::RemoteChanged));
}

/// A server that accepts the connection and then says nothing must not keep the app waiting forever.
#[tokio::test]
async fn a_silent_server_is_a_timeout_and_pausing_is_not() {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let address = format!("http://{}/", listener.local_addr().unwrap());
    let timeout = PackError::Network("the server didn’t answer in time".into());
    let result = impatient().fetch(&address, 100).await;
    assert_eq!(result, Err(timeout.clone()));

    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let address = format!("{}/a", bucket.server.address());
    bucket.server.fail(Fault::Stall);
    assert_eq!(fetch(&impatient(), &address).await, Err(timeout));
    // This takes longer as a whole, but never without any data for so long.
    bucket.server.fail(Fault::Slow);
    assert_eq!(fetch(&impatient(), &address).await.unwrap().len(), 2000);
}

#[tokio::test]
async fn a_server_that_is_not_there_is_a_network_error() {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let server = listener.local_addr().unwrap();
    drop(listener);
    // Too long for a name, so nobody has to be asked for it.
    let nobody = "a".repeat(64);
    for (address, reason) in [
        (server.to_string(), "the server can’t be reached"),
        (
            nobody,
            "the server can’t be found, so there may be no internet connection",
        ),
    ] {
        let address = format!("http://{address}/");
        let result = Bucket::fetcher().fetch(&address, 100).await;
        assert_eq!(result, Err(PackError::Network(reason.into())));
    }
}

#[tokio::test]
async fn a_connection_that_ends_early_is_a_network_error() {
    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let address = format!("{}/a", bucket.server.address());
    bucket.server.fail(Fault::Truncate);
    let interrupted = PackError::Network("the connection was interrupted".into());
    assert_eq!(fetch(&bucket.fetcher, &address).await, Err(interrupted));
}

struct Recorder {
    proxy: Option<String>,
    asked: Mutex<Vec<String>>,
}

impl ProxyResolver for Recorder {
    fn proxy(&self, url: String) -> Option<String> {
        lock(&self.asked).push(url);
        self.proxy.clone()
    }
}

#[tokio::test]
async fn the_app_decides_about_the_proxy() {
    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let recorder = Arc::new(Recorder {
        proxy: Some(bucket.server.address()),
        asked: Mutex::default(),
    });
    let fetcher = HttpFetcher::new("1".into(), Some(recorder.clone()));
    // Only the proxy can answer for this address.
    let address = "http://bucket.invalid/a";
    assert_eq!(fetch(&fetcher, address).await.unwrap().len(), 2000);
    assert_eq!(bucket.server.requests()[0].target, address);
    let asked = lock(&recorder.asked).clone();
    assert!(!asked.is_empty());
    assert!(asked.iter().all(|url| url == "http://bucket.invalid/"));

    // As when the apps call
    let fetcher = HttpFetcher::new("1".into(), Some(recorder));
    let work = async move { fetch(&fetcher, address).await };
    assert_eq!(call(None, work).await.unwrap().len(), 2000);
}

#[tokio::test]
async fn redirects_keep_the_range() {
    let bucket = Bucket::new();
    fs::write(bucket.file("a"), media(1, 5000)).unwrap();
    let address = format!("{}/moved/moved/a", bucket.server.address());
    let part = fetch(&bucket.fetcher, &address).await.unwrap();
    assert_eq!(part, media(1, 5000)[10..2010]);
    let requests = bucket.server.requests();
    assert_eq!(requests.len(), 3);
    for request in requests {
        assert_eq!(request.range(), Some((10, 2009)));
        assert_eq!(request.header("referer"), None);
    }
    // One redirect after the other
    let address = format!("{}/{}a", bucket.server.address(), "moved/".repeat(51));
    let result = fetch(&bucket.fetcher, &address).await;
    assert_eq!(result, Err(PackError::Http(302)));
}

#[test]
fn redirects_stay_secure() {
    let url = |address: &str| Url::parse(address).unwrap();
    let (secure, open) = (url("https://a.example"), url("http://a.example"));
    assert!(may_follow(std::slice::from_ref(&secure), &secure));
    assert!(may_follow(std::slice::from_ref(&open), &open));
    assert!(may_follow(std::slice::from_ref(&open), &secure));
    assert!(!may_follow(std::slice::from_ref(&secure), &open));
    assert!(!may_follow(&[open.clone(), secure], &open));
}

#[test]
fn only_the_part_that_was_asked_for_is_accepted() {
    let check = |header, total| {
        let status = StatusCode::PARTIAL_CONTENT;
        check_part(status, Some(header), &(10..20), total)
    };
    assert_eq!(check("bytes 10-19/100", None), Ok(()));
    assert_eq!(check("bytes 10-19/100", Some(100)), Ok(()));
    assert_eq!(check("bytes 10-19/*", Some(100)), Ok(()));
    let changed = Err(PackError::RemoteChanged);
    assert_eq!(check("bytes 10-19/101", Some(100)), changed);
    for header in [
        "",
        "bytes 10-18/100",
        "bytes 9-19/100",
        "bytes */100",
        "bytes 10-19",
        "bytes 10-19/x",
        "items 10-19/100",
    ] {
        let result = check(header, None);
        assert_eq!(result, Err(PackError::RangeNotSupported), "{header}");
    }
    for (status, error) in [
        (StatusCode::PARTIAL_CONTENT, PackError::RangeNotSupported),
        (StatusCode::OK, PackError::RangeNotSupported),
        (StatusCode::RANGE_NOT_SATISFIABLE, PackError::RemoteChanged),
        (StatusCode::FORBIDDEN, PackError::Http(403)),
    ] {
        assert_eq!(check_part(status, None, &(10..20), None), Err(error));
    }
}
