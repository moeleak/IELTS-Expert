//! Where question packs come from.

mod file_source;
pub mod files;
mod http;
mod local_cache;
mod pack_file;
mod pack_library;
mod pack_source;
mod proxy;
mod remote_source;
#[cfg(test)]
mod tests;

pub use http::HttpFetcher;
pub use proxy::ProxyResolver;
pub use remote_source::DownloadProgress;

pub(crate) use file_source::FilePackSource;
pub(crate) use http::HttpFetching;
pub(crate) use pack_file::PackFile;
pub(crate) use pack_library::PackLibrary;
pub(crate) use pack_source::PackSource;
pub(crate) use remote_source::RemotePackSource;
