-- MySQL dump 10.13  Distrib 8.0.46, for Win64 (x86_64)
--
-- Host: localhost    Database: time_management_db
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `users`
--

DROP TABLE IF EXISTS `users`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `users` (
  `user_id` int NOT NULL AUTO_INCREMENT,
  `full_name` varchar(100) NOT NULL,
  `email` varchar(100) NOT NULL,
  `password_hash` varchar(255) NOT NULL,
  `role` enum('Admin','Manager1','Manager2','Employee') DEFAULT 'Employee',
  `department_id` int DEFAULT NULL,
  `manager_id` int DEFAULT NULL,
  `is_active` tinyint(1) DEFAULT '1',
  `created_at` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  `two_factor_last_used_step` bigint DEFAULT NULL,
  `two_factor_failed_attempts` int NOT NULL DEFAULT '0',
  `two_factor_locked_until` datetime DEFAULT NULL,
  `two_factor_enabled` tinyint(1) NOT NULL DEFAULT '0',
  `two_factor_secret` varchar(255) DEFAULT NULL,
  `two_factor_pending_secret` varchar(255) DEFAULT NULL,
  `manager_code` int DEFAULT NULL,
  PRIMARY KEY (`user_id`),
  UNIQUE KEY `email` (`email`),
  UNIQUE KEY `manager_code` (`manager_code`),
  KEY `department_id` (`department_id`),
  KEY `manager_id` (`manager_id`),
  CONSTRAINT `users_ibfk_1` FOREIGN KEY (`department_id`) REFERENCES `departments` (`department_id`),
  CONSTRAINT `users_ibfk_2` FOREIGN KEY (`manager_id`) REFERENCES `users` (`user_id`)
) ENGINE=InnoDB AUTO_INCREMENT=17 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `users`
--

LOCK TABLES `users` WRITE;
/*!40000 ALTER TABLE `users` DISABLE KEYS */;
INSERT INTO `users` VALUES (1,'John Doe','john@example.com','john@123','Employee',1,13,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(2,'Rahul','rashul@example.com','rahul@123','Employee',2,13,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(3,'Arun Kumar','arun@example.com','arun@123','Employee',3,13,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(4,'Priya Sharma','priya@example.com','priya@123','Employee',4,14,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(5,'Kiran Raj','kiran@example.com','kiran@123','Employee',5,14,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(6,'Hanish','yashwanthyashu282004@gmail.com','$2a$11$cY9etjK3Fm2ptgzHncypf.jhC0.vy/BJUELyn2O14oPR1BKbb.KkK','Employee',1,13,1,'2026-12-09 12:22:31',59907523,0,NULL,1,'CfDJ8KpgzoaibkpCl4R2VqZNW3LCDof9n-Y52UYTLjVhC4OYPHlIjXXN4h5G2NP3-SXeLwnxMzvcE46lbr_Wn4AkMhjKULeX5Kh3uwamdz4jU4gzt1rQJXlzHW9ekGHcOiUWkavO6VZzfoPiaxADqhf8xk0YtQ81Etdl1HDJsZSP_doL',NULL,NULL),(7,'Venu','venu@example.com','venu@123','Employee',4,14,1,'2026-12-09 12:22:31',NULL,0,NULL,0,NULL,NULL,NULL),(10,'System Admin','yashuks280@gmail.com','$2a$11$mlJ3JXWh6qT1RNanXp59BuKxlT1jLItluIKwhE7RN96w3n2X36E6a','Admin',NULL,NULL,1,'2026-12-09 12:23:49',59908065,0,NULL,1,'CfDJ8KpgzoaibkpCl4R2VqZNW3Kiz62Wg1UrShjIxzPFHivsqU0N_uHxbRFcXiQIp0JBRlI5taQgQtAVx1ykfm7FL9tqqzo3n2MXlzwOXO0fGQeDh_SXNsqUZgsgrBH_WzdF0Bl0ywbEQMP0_EEYwZkH8E61FB1gnWtGaK341B_531_I',NULL,NULL),(13,'Manager 1','yashwanthyashu2820041@gmail.com','$2a$11$/3Wz9nJufWRA0GxDwkX3L.4vj2R4KzX0QaUKtjd7MzFdK0U4ttx5S','Manager1',NULL,NULL,1,'2026-12-09 12:24:27',59907526,0,NULL,1,'CfDJ8KpgzoaibkpCl4R2VqZNW3JAk8ZIXUbuh_xPCDMhU0vpBCJBMVw2jN0wwu0KsjYxwGd5Q7PhtSjbK3A4IUWzpz9Nnu1IbqZPeqUZKCXd4WdYsd6vHzwkAPA1WACKms5G1G09UkiaIsLlHQBGfCKdO1wBe4Y0-lYw15wsFjsFc24E',NULL,1),(14,'Manager 2','manager2@example.com','Manager2@123','Manager2',NULL,NULL,1,'2026-12-09 12:24:27',NULL,0,NULL,0,NULL,NULL,2),(16,'somu','somu@example.com','$2a$11$VdhJWlB1hWxtWmEXzvDEpee9NCBj5NH.NLikawpGan0H4GtDu7vBe','Employee',1,13,0,'2026-12-10 06:31:23',NULL,0,NULL,0,NULL,NULL,NULL);
/*!40000 ALTER TABLE `users` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:57
