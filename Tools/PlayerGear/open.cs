tap("Agacharse"); if (!input.Crouch) throw new System.Exception("Crouch");
tap("Agacharse"); if (input.Crouch) throw new System.Exception("Stand");
tap("Mochila"); return "Opened";
