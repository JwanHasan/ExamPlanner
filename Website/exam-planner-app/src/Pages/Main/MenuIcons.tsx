import type { ReactNode } from "react";

const Icon = ({ children }: { children: ReactNode }) => (
    <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
        {children}
    </svg>
);

export const CreatePlanIcon = () => (
    <Icon>
        <rect x="3.5" y="5" width="17" height="15" rx="1.5" />
        <path d="M3.5 9.5h17M8 3v4M16 3v4M12 12.5v5M9.5 15h5" />
    </Icon>
);

export const EditPlanIcon = () => (
    <Icon>
        <rect x="3.5" y="5" width="17" height="15" rx="1.5" />
        <path d="M3.5 9.5h17M8 3v4M16 3v4M10 17.5l.5-2 4-4 1.5 1.5-4 4z" />
    </Icon>
);

export const ScanIcon = () => (
    <Icon>
        <circle cx="10.5" cy="10.5" r="6" />
        <path d="M15 15l5.5 5.5M8 10.5l1.8 1.8 3.2-3.6" />
    </Icon>
);

export const ExportIcon = () => (
    <Icon>
        <path d="M12 3.5v11M7.5 10l4.5 4.5 4.5-4.5M4 15.5v4h16v-4" />
    </Icon>
);

export const ImportIcon = () => (
    <Icon>
        <path d="M12 14.5v-11M7.5 8L12 3.5 16.5 8M4 15.5v4h16v-4" />
    </Icon>
);

export const DataIcon = () => (
    <Icon>
        <rect x="3.5" y="4.5" width="17" height="15" rx="1.5" />
        <path d="M3.5 9.5h17M3.5 14.5h17M9.5 9.5v10" />
    </Icon>
);

export const NotesIcon = () => (
    <Icon>
        <path d="M5 4.5h14v11l-4 4H5z" />
        <path d="M19 15.5h-4v4M8.5 9h7M8.5 12.5h4.5" />
    </Icon>
);

export const RoomIcon = () => (
    <Icon>
        <path d="M6 20.5V4.5h9v16M3.5 20.5h17M15 6.5h3.5v14" />
        <circle cx="12.5" cy="12.5" r="0.6" fill="currentColor" />
    </Icon>
);
