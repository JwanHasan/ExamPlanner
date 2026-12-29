import { HashRouter, Navigate, Route, Routes } from "react-router-dom";
import { AuthProvider } from "./api/features/auth/AuthContext.tsx";
import { RequireAuth } from "./api/features/auth/RequireAuth.tsx";
import { ADMIN, STUDENT, TEACHER } from "./api/features/auth/roles.ts";
import Login from "./Pages/Login.tsx";
import MainPage from "./Pages/Main/MainPage.tsx";
import EditPlan from "./Pages/EditPlan/EditPlan.tsx";
import CreatePlan from "./Pages/CreatePlan.tsx";
import ExportPlanPage from "./Pages/ExportPlanPage.tsx";
import ImportPage from "./Pages/Import/ImportPage.tsx";
import ImportedDataPage from "./Pages/ImportedDataPage.tsx";
import ExamNotesPage from "./Pages/ExamNotesPage.tsx";
import MyCoursesPage from "./Pages/MyCoursesPage.tsx";
import MyExamsPage from "./Pages/MyExams/MyExamsPage.tsx";
import AvailableRoomsPage from "./Pages/AvailableRoomsPage.tsx";
import "./App.css";

function App() {
    return (
        <AuthProvider>
            <HashRouter>
                <Routes>
                    <Route path="/" element={<Login />}/>

                    {/* Planners only */}
                    <Route path="/Main" element={<RequireAuth roles={[ADMIN]}><MainPage /></RequireAuth>}/>
                    <Route path="/CreatePlan" element={<RequireAuth roles={[ADMIN]}><CreatePlan /></RequireAuth>}/>
                    <Route path="/export" element={<RequireAuth roles={[ADMIN]}><ExportPlanPage /></RequireAuth>}/>
                    <Route path="/import" element={<RequireAuth roles={[ADMIN]}><ImportPage /></RequireAuth>}/>

                    {/* Planners and teachers */}
                    <Route path="/imported-data" element={<RequireAuth roles={[ADMIN, TEACHER]}><ImportedDataPage /></RequireAuth>}/>
                    <Route path="/exam-notes" element={<RequireAuth roles={[ADMIN, TEACHER]}><ExamNotesPage /></RequireAuth>}/>

                    {/* Students */}
                    <Route path="/my-exams" element={<RequireAuth roles={[STUDENT]}><MyExamsPage /></RequireAuth>}/>
                    <Route path="/my-courses" element={<RequireAuth roles={[STUDENT]}><MyCoursesPage /></RequireAuth>}/>

                    {/* The calendar: planners and teachers (editing is limited to planners inside the page) */}
                    <Route path="/EditPlan" element={<RequireAuth roles={[ADMIN, TEACHER]}><EditPlan /></RequireAuth>}/>
                    <Route path="/rooms" element={<RequireAuth roles={[ADMIN, TEACHER]}><AvailableRoomsPage /></RequireAuth>}/>
                    <Route path="/plan" element={<RequireAuth roles={[ADMIN, TEACHER]}><EditPlan /></RequireAuth>}/>

                    <Route path="*" element={<Navigate to="/" replace/>}/>
                </Routes>
            </HashRouter>
        </AuthProvider>
    );
}

export default App;
