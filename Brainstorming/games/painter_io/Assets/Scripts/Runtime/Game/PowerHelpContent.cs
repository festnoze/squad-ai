namespace PainterIO.Runtime
{
    /// <summary>Player-facing explanations of each configurable power or rule, in the current language.</summary>
    public static class PowerHelpContent
    {
        public static string Description(string id)
        {
            bool fr = Strings.Language == Strings.French;
            switch (id)
            {
                case PowerIds.Inertia:
                    return fr ? "Limite la vitesse à laquelle la bille tourne : ses virages sont plus amples. Le réglage contrôle sa rotation maximale."
                              : "Limits how quickly the player turns, making wider curves. The setting controls the maximum turning rate.";
                case PowerIds.Coalescence:
                    return fr ? "Après un retour sans fil coupé, les petits trous neutres entièrement entourés par ton territoire se remplissent. La taille maximale est réglable."
                              : "After returning with an uncut trail, small neutral holes completely surrounded by your territory fill in. Their maximum size is adjustable.";
                case PowerIds.Propagation:
                    return fr ? "À intervalles réguliers, ton territoire gagne des anneaux de terrain neutre voisin. Il ne prend pas directement le terrain adverse."
                              : "At regular intervals, your territory grows into neighboring neutral land. It does not directly take enemy territory.";
                case PowerIds.ScorchedEarth:
                    return fr ? "Après une élimination, le terrain libéré reste brûlé un temps : la propagation et la coalescence ne le remplissent pas. Une capture normale reste possible."
                              : "After an elimination, freed land stays scorched for a while: propagation and coalescence cannot fill it. Normal captures still work.";
                case PowerIds.Conduction:
                    return fr ? "Tu te déplaces plus vite sur ton propre territoire. Le multiplicateur de vitesse est réglable."
                              : "You move faster on your own territory. The speed multiplier is adjustable.";
                case PowerIds.ArcReach:
                    return fr ? "Ton contact atteint plus loin pour couper le fil adverse : tu peux le toucher à plus grande distance. La portée est réglable."
                              : "Your contact reaches farther when cutting an opponent's trail. The reach is adjustable.";
                case PowerIds.KillInheritance:
                    return fr ? "Si ton étincelle élimine un adversaire et que tu es encore en vie, tu récupères une part réglable de son territoire libéré."
                              : "If your spark eliminates an opponent and you are still alive, you inherit an adjustable share of their freed territory.";
                case PowerIds.BoostBonus:
                    return fr ? "Un bonus apparaît sur le terrain. Touche-le pour accélérer temporairement ; son délai d'apparition et sa durée sont réglables."
                              : "A pickup appears on the field. Touch it for a temporary speed boost; its spawn interval and duration are adjustable.";
                case PowerIds.ShieldBonus:
                    return fr ? "Touche le bonus pour protéger temporairement ton fil des coupures. Il éteint une étincelle en cours, mais la boucle déjà coupée reste perdue."
                              : "Touch the pickup to temporarily protect your trail from cuts. It extinguishes an active spark, but an already cut loop remains lost.";
                case PowerIds.SelfCross:
                    return fr ? "Activé, tu peux recroiser ton propre fil sans mourir. Désactivé, ce croisement t'élimine immédiatement et le lasso devient indisponible."
                              : "When on, you can cross your own trail safely. When off, crossing it eliminates you immediately and the lasso is unavailable.";
                case PowerIds.Lasso:
                    return fr ? "À chaque sortie, recroise ton fil pour former une poche provisoire. Elle est conquise lorsque tu rentres sans coupure. Nécessite le croisement libre."
                              : "On each exit, cross your trail to form a pending pocket. It is captured when you return without a cut. Requires safe self-crossing.";
                case PowerIds.SparkSpeed:
                    return fr ? "Lorsqu'un adversaire coupe ton fil, une étincelle te poursuit le long de celui-ci. Ce facteur règle sa vitesse ; rentre avant qu'elle te rattrape."
                              : "When an opponent cuts your trail, a spark chases you along it. This factor controls its speed; return home before it catches you.";
                case PowerIds.BorderRide:
                    return fr ? "Longe la frontière de l'arène : après le délai réglé, tu accélères et suis le bord. L'accélération cesse si une étincelle te poursuit."
                              : "Follow the arena boundary: after the configured delay you accelerate and follow the edge. The acceleration stops while a spark is chasing you.";
                case PowerIds.SeveredTerritory:
                    return fr ? "Quand une capture coupe un territoire adverse en morceaux, choisis le devenir des morceaux séparés : neutres, attribués au preneur ou conservés par leur propriétaire."
                              : "When a capture splits an opponent's territory, choose what happens to the separated pieces: neutral, given to the capturer, or kept by their owner.";
                case PowerIds.BridgeBand:
                    return fr ? "Règle la demi-largeur de la bande qui peut relier des zones de territoire gagnées, notamment lors d'un héritage."
                              : "Sets the half-width of the band that can connect newly gained territory, including inherited land.";
                case PowerIds.ConquestGoal:
                    return fr ? "Quand un joueur atteint la part de territoire réglée, il gagne immédiatement la manche. Désactive cette règle pour retirer cet objectif."
                              : "When a player reaches the configured share of territory, they immediately win the round. Turn this off to remove that goal.";
                case PowerIds.RoundDuration:
                    return fr ? "Fixe la limite de temps de la manche. À la fin du temps, le plus grand territoire l'emporte ; une égalité partage la première place."
                              : "Sets the round's time limit. When time runs out, the largest territory wins; tied players share first place.";
                case PowerIds.CountryScale:
                    return fr ? "Choisis la taille de l'arène du pays : une valeur plus élevée donne plus d'espace à parcourir et à conquérir."
                              : "Choose the size of the country arena: a higher value gives you more space to travel and conquer.";
                case PowerIds.BotDifficulty:
                    return fr ? "Règle la compétence des adversaires : à faible difficulté, ils réagissent moins vite et commettent davantage d'erreurs."
                              : "Sets opponent skill: at lower difficulty, bots react more slowly and make more mistakes.";
                default:
                    return fr ? "Description indisponible." : "Description unavailable.";
            }
        }
    }
}
