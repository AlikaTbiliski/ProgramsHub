import catalogData from "./catalog.json";

export type CategoryId =
  | "browsers"
  | "software"
  | "utilities"
  | "drivers"
  | "tweaks";

export interface Program {
  id: string;
  name: string;
  category: CategoryId;
  version: string;
  sizeBytes: number;
  description: string;
  color: string;
  glyph: string;
  iconPath: string;
  downloadUrl: string;
  fileName: string;
  installArgs: string[];
  enabled: boolean;
}

export const categories: { id: CategoryId; label: string }[] = [
  { id: "browsers", label: "Browsers" },
  { id: "software", label: "Software" },
  { id: "utilities", label: "Utilities" },
  { id: "drivers", label: "Drivers" },
  { id: "tweaks", label: "Tweaks" },
];

export const programs = (catalogData as { programs: Program[] }).programs.filter(
  (program) => program.enabled,
);

export const programTemplate = `{
  "enabled": true,
  "id": "my-program",
  "name": "My Program",
  "category": "software",
  "version": "1.0.0",
  "sizeBytes": 0,
  "description": "Short description",
  "color": "#8cbcff",
  "glyph": "M",
  "iconPath": "/icons/my-program.png",
  "downloadUrl": "https://example.com/my-program-setup.exe",
  "fileName": "my-program-setup.exe",
  "installArgs": []
}`;
