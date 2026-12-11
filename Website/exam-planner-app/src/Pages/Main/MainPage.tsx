import { useNavigate } from "react-router-dom";
import { useAuth } from "../../api/features/auth/useAuth.ts";
import TopBar from "../Shared/TopBar.tsx";
import MenuCard from "./MenuCard.tsx";
import { MENU } from "./menuItems.ts";
import "../Themes/MitVia.css";
import "../Themes/Main.css";

const MainPage = () => {
    const navigate = useNavigate();
    const { user } = useAuth();
    const name = user?.name || user?.email || "";

    return (
        <div className="via-page">
            {/* Top bar */}
            <TopBar />

            {/* Title bar */}
            <div className="via-titlebar">
                <div>
                    <h1>Main menu</h1>
                    <p className="main-welcome">Welcome{name ? `, ${name}` : ""}</p>
                </div>
            </div>

            {/* Menu */}
            <main className="via-content">
                {MENU.map(section => (
                    <section key={section.title} className="main-section" aria-label={section.title}>
                        <h2 className="main-section-title">{section.title}</h2>
                        <div className="main-grid">
                            {section.items.map(item => (
                                <MenuCard key={item.title} item={item} onOpen={navigate} />
                            ))}
                        </div>
                    </section>
                ))}
            </main>
        </div>
    );
};

export default MainPage;
