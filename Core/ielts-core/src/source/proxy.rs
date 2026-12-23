use std::sync::Arc;

use tokio::runtime::{Handle, RuntimeFlavor};
use tokio::task::block_in_place;

/// Finds the proxy for an address in the settings of the system. The apps know more ways to set one than this library does, such as a script, and notice when the user changes it.
#[uniffi::export(foreign)]
pub trait ProxyResolver: Send + Sync {
    /// Gets an address without its path. Returns another one such as "http://127.0.0.1:7890" or "socks5://127.0.0.1:7891", or nothing for a direct connection.
    fn proxy(&self, url: String) -> Option<String>;
}

/// Asks the app for every new connection, also for those of redirects.
pub(super) fn from_app(resolver: Arc<dyn ProxyResolver>) -> reqwest::Proxy {
    reqwest::Proxy::custom(move |url| {
        let find = || resolver.proxy(url.to_string());
        // Windows may have to look for a script in the network first. The other calls go on meanwhile.
        match Handle::try_current().map(|runtime| runtime.runtime_flavor()) {
            Ok(RuntimeFlavor::MultiThread) => block_in_place(find),
            _ => find(),
        }
    })
}
