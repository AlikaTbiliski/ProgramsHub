use std::{
    fs::{self, OpenOptions},
    io,
    path::{Path, PathBuf},
    process::Command,
};

use reqwest::{blocking::Client, Url};
use serde::{Deserialize, Serialize};
use tauri::{AppHandle, Manager};

#[tauri::command]
fn get_app_version() -> &'static str {
    env!("CARGO_PKG_VERSION")
}

#[derive(Deserialize)]
struct ProgramCatalog {
    programs: Vec<CatalogProgram>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct CatalogProgram {
    id: String,
    name: String,
    enabled: bool,
    download_url: String,
    file_name: String,
    #[serde(default)]
    install_args: Vec<String>,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct InstallResult {
    path: String,
    launched: bool,
}

#[tauri::command]
async fn install_program(app: AppHandle, program_id: String) -> Result<InstallResult, String> {
    let catalog: ProgramCatalog = serde_json::from_str(include_str!("../../src/catalog.json"))
        .map_err(|error| format!("Could not read the app catalog: {error}"))?;
    let program = catalog
        .programs
        .into_iter()
        .find(|program| program.id == program_id && program.enabled)
        .ok_or_else(|| format!("No enabled catalog entry exists for '{program_id}'."))?;

    validate_file_name(&program.file_name)?;
    let url = validate_download_url(&program.download_url, &program.name)?;

    let download_dir = app
        .path()
        .download_dir()
        .map_err(|error| format!("Could not locate the Downloads folder: {error}"))?;

    tauri::async_runtime::spawn_blocking(move || download_and_launch(program, download_dir, url))
        .await
        .map_err(|error| format!("The installer task failed: {error}"))?
}

fn validate_file_name(file_name: &str) -> Result<(), String> {
    let invalid = file_name.is_empty()
        || file_name == "."
        || file_name == ".."
        || file_name.ends_with([' ', '.'])
        || file_name
            .chars()
            .any(|character| character.is_control() || r#"<>:"/\|?*"#.contains(character))
        || Path::new(file_name)
            .file_name()
            .and_then(|name| name.to_str())
            != Some(file_name);

    if invalid {
        return Err("The catalog fileName must be a plain file name.".to_string());
    }

    let stem = Path::new(file_name)
        .file_stem()
        .and_then(|stem| stem.to_str())
        .unwrap_or_default()
        .to_ascii_uppercase();
    if matches!(stem.as_str(), "CON" | "PRN" | "AUX" | "NUL")
        || (stem.len() == 4
            && (stem.starts_with("COM") || stem.starts_with("LPT"))
            && matches!(stem.as_bytes()[3], b'1'..=b'9'))
    {
        return Err("The catalog fileName is reserved by Windows.".to_string());
    }

    Ok(())
}

fn validate_download_url(download_url: &str, program_name: &str) -> Result<Url, String> {
    let url = Url::parse(download_url)
        .map_err(|error| format!("Invalid download URL for {program_name}: {error}"))?;
    if url.scheme() != "https" || url.host_str().is_none() {
        return Err(format!(
            "The download URL for {program_name} must use HTTPS."
        ));
    }
    Ok(url)
}

fn download_and_launch(
    program: CatalogProgram,
    download_dir: PathBuf,
    url: Url,
) -> Result<InstallResult, String> {
    fs::create_dir_all(&download_dir)
        .map_err(|error| format!("Could not create the Downloads folder: {error}"))?;

    let client = Client::builder()
        .connect_timeout(std::time::Duration::from_secs(30))
        .timeout(std::time::Duration::from_secs(15 * 60))
        .redirect(reqwest::redirect::Policy::custom(|attempt| {
            if attempt.url().scheme() == "https" {
                attempt.follow()
            } else {
                attempt.stop()
            }
        }))
        .user_agent(concat!("ProgramsHub/", env!("CARGO_PKG_VERSION")))
        .build()
        .map_err(|error| format!("Could not prepare the download client: {error}"))?;
    let mut response = client
        .get(url)
        .send()
        .and_then(reqwest::blocking::Response::error_for_status)
        .map_err(|error| format!("Could not download {}: {error}", program.name))?;

    if !response.status().is_success() {
        return Err(format!(
            "Could not download {}: the server returned HTTP {}.",
            program.name,
            response.status()
        ));
    }
    if response.url().scheme() != "https" {
        return Err(format!(
            "The download for {} redirected to a non-HTTPS URL.",
            program.name
        ));
    }

    let destination = unique_download_path(&download_dir, &program.file_name);
    let partial_path = destination.with_file_name(format!(
        "{}.partial",
        destination
            .file_name()
            .and_then(|name| name.to_str())
            .unwrap_or_default()
    ));
    let download_result = (|| -> Result<(), String> {
        let mut file = OpenOptions::new()
            .write(true)
            .create_new(true)
            .open(&partial_path)
            .map_err(|error| format!("Could not create the installer file: {error}"))?;
        let bytes_written = io::copy(&mut response, &mut file)
            .map_err(|error| format!("Could not save {}: {error}", program.name))?;
        if bytes_written == 0 {
            return Err(format!("The download for {} was empty.", program.name));
        }
        file.sync_all()
            .map_err(|error| format!("Could not finish saving {}: {error}", program.name))?;
        fs::rename(&partial_path, &destination)
            .map_err(|error| format!("Could not finalize the installer file: {error}"))?;
        Ok(())
    })();
    if download_result.is_err() {
        let _ = fs::remove_file(&partial_path);
    }
    download_result?;

    let extension = destination
        .extension()
        .and_then(|extension| extension.to_str())
        .unwrap_or_default();
    let launched = if extension.eq_ignore_ascii_case("exe") {
        Command::new(&destination)
            .args(&program.install_args)
            .spawn()
            .map_err(|error| {
                format!(
                    "Downloaded {}, but could not start it: {error}",
                    program.name
                )
            })?;
        true
    } else if extension.eq_ignore_ascii_case("msi") {
        Command::new("msiexec.exe")
            .arg("/i")
            .arg(&destination)
            .args(&program.install_args)
            .spawn()
            .map_err(|error| {
                format!(
                    "Downloaded {}, but could not start it: {error}",
                    program.name
                )
            })?;
        true
    } else {
        false
    };

    Ok(InstallResult {
        path: destination.to_string_lossy().into_owned(),
        launched,
    })
}

fn unique_download_path(download_dir: &Path, file_name: &str) -> PathBuf {
    let original = download_dir.join(file_name);
    if !original.exists() && !partial_path(&original).exists() {
        return original;
    }

    let stem = Path::new(file_name)
        .file_stem()
        .and_then(|stem| stem.to_str())
        .unwrap_or(file_name);
    let extension = Path::new(file_name)
        .extension()
        .and_then(|extension| extension.to_str());

    for index in 1.. {
        let candidate_name = match extension {
            Some(extension) => format!("{stem} ({index}).{extension}"),
            None => format!("{stem} ({index})"),
        };
        let candidate = download_dir.join(candidate_name);
        if !candidate.exists() && !partial_path(&candidate).exists() {
            return candidate;
        }
    }

    unreachable!()
}

fn partial_path(destination: &Path) -> PathBuf {
    destination.with_file_name(format!(
        "{}.partial",
        destination
            .file_name()
            .and_then(|name| name.to_str())
            .unwrap_or_default()
    ))
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![get_app_version, install_program])
        .run(tauri::generate_context!())
        .expect("failed to run Programs Hub");
}

#[cfg(test)]
mod tests {
    use super::{validate_download_url, validate_file_name};

    #[test]
    fn accepts_plain_file_names() {
        assert!(validate_file_name("my-installer.exe").is_ok());
        assert!(validate_file_name("archive.tar.gz").is_ok());
    }

    #[test]
    fn rejects_paths_and_reserved_windows_names() {
        assert!(validate_file_name("..\\outside.exe").is_err());
        assert!(validate_file_name("C:outside.exe").is_err());
        assert!(validate_file_name("NUL.exe").is_err());
        assert!(validate_file_name("installer.exe.").is_err());
    }

    #[test]
    fn requires_https_download_urls() {
        assert!(validate_download_url("https://example.com/setup.exe", "Example").is_ok());
        assert!(validate_download_url("http://example.com/setup.exe", "Example").is_err());
        assert!(validate_download_url("file:///setup.exe", "Example").is_err());
    }
}
