import type { ComponentType } from "react";
import { CreatePlanIcon, DataIcon, EditPlanIcon, ExportIcon, ImportIcon, NotesIcon, RoomIcon, ScanIcon } from "./MenuIcons.tsx";

export interface MenuItem {
    title: string;
    description: string;
    path?: string;
    icon: ComponentType;
}

export interface MenuSection {
    title: string;
    items: MenuItem[];
}

// ---------- Menu ----------

export const MENU: MenuSection[] = [
    {
        title: "Exam plan",
        items: [
            { title: "Create plan", description: "Start a new exam plan for an exam month.", path: "/CreatePlan", icon: CreatePlanIcon },
            { title: "Edit exam plan", description: "Add, move and remove exams in the calendar.", path: "/EditPlan", icon: EditPlanIcon },
            { title: "Scan plan", description: "Check the exam plan for conflicts.", icon: ScanIcon },
            { title: "Export exam plan", description: "Download the exam plan to share it.", path: "/export", icon: ExportIcon }
        ]
    },
    {
        title: "Data",
        items: [
            { title: "Import data", description: "Upload the planning-element export or the Opslagsark.", path: "/import", icon: ImportIcon },
            { title: "View data", description: "See and edit the imported courses.", path: "/imported-data", icon: DataIcon },
            { title: "Exam notes", description: "Read and write the teachers' notes on exams.", path: "/exam-notes", icon: NotesIcon },
            { title: "Available rooms", description: "Find the rooms that are free on a day.", path: "/rooms", icon: RoomIcon }
        ]
    }
];
