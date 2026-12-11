import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../api/features/auth/useAuth.ts";
import { homePathFor } from "../../api/features/auth/roles.ts";
import viaLogo from "../Assets/via-logo-small.png";

const TopBar = () => {
    const { user, signOut } = useAuth();
    const navigate = useNavigate();

    const logOut = () => {
        signOut();
        navigate("/", { replace: true });
    };

    return (
        <header className="via-topbar">
            <Link className="via-brand" to={homePathFor(user)}>
                <img src={viaLogo} alt="VIA University College" />
                <span>Exam Plan</span>
            </Link>
            {user && (
                <div className="via-account">
                    <span className="via-user" title={user.email}>
                        {user.name || user.email}
                    </span>
                    <button type="button" className="via-logout" onClick={logOut}>
                        Log out
                    </button>
                </div>
            )}
        </header>
    );
};

export default TopBar;
