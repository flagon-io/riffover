/**
 * Pre-alpha only: builds are unsigned and installing takes a SmartScreen click-through, so clicking a download
 * button also opens a small window with the install steps (components/sections/InstallGuide.tsx). The download
 * starts either way; the window never stands in front of it. Set to false to retire the window once builds are
 * signed and installing is unremarkable; the download page's own AFTER YOU DOWNLOAD section stays.
 */
export const showInstallGuide = true;
